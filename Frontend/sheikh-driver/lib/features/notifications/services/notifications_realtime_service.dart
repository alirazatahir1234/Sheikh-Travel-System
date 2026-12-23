import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:signalr_netcore/signalr_client.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/config/app_config.dart';

/// SignalR subscriber for `/hubs/notifications` (NotificationHub.cs).
///
/// Mirrors [FleetRealtimeService]'s shape: a singleton with an identity, a
/// generation counter so late connects don't resurrect a sign-out, and an
/// automatic + manual reconnect loop. The hub emits `ReceiveNotification` for
/// both user-targeted and dispatcher-group payloads; we don't parse the body
/// here — a tick on [updates] is enough for the notifications provider to
/// invalidate its list and the badge, without waiting for FCM to make the
/// phone go through its own round-trip.
class NotificationsRealtimeService {
  NotificationsRealtimeService._();
  static final instance = NotificationsRealtimeService._();

  HubConnection? _connection;
  final _updates = StreamController<void>.broadcast();
  Stream<void> get updates => _updates.stream;

  String? _identity;
  int _generation = 0;
  bool _wanted = false;
  bool _connecting = false;
  Timer? _reconnectTimer;
  int _reconnectAttempt = 0;
  static const _reconnectBackoffSeconds = [2, 5, 10, 30, 60];
  static const _storage = FlutterSecureStorage();

  bool get isConnected => _connection?.state == HubConnectionState.Connected;

  Future<String> _currentToken() async =>
      (await AuthHeaderCache.accessToken(_storage)) ?? '';

  Future<bool> _hasAuthToken() async => (await _currentToken()).isNotEmpty;

  /// Connects as [identity] (`tenantId:userId`). A connection that belongs to
  /// another account is torn down first.
  Future<void> connect({required String identity}) async {
    if (_identity != null && _identity != identity) await disconnect();
    _identity = identity;
    _wanted = true;
    final state = _connection?.state;
    if (_connecting ||
        state == HubConnectionState.Connected ||
        state == HubConnectionState.Connecting ||
        state == HubConnectionState.Reconnecting) {
      return;
    }
    _connecting = true;
    final gen = _generation;
    try {
      await _connectOnce(gen);
    } finally {
      if (gen == _generation) _connecting = false;
    }
  }

  Future<void> _connectOnce(int gen) async {
    if (!await _hasAuthToken()) return;
    if (gen != _generation) return;

    try {
      debugPrint(
          '[NotificationsRealtime] connecting to ${AppConfig.notificationsHubUrl}');
      final connection = HubConnectionBuilder()
          .withUrl(
            AppConfig.notificationsHubUrl,
            options: HttpConnectionOptions(
              transport: HttpTransportType.WebSockets,
              accessTokenFactory: _currentToken,
              logMessageContent: kDebugMode,
              requestTimeout: 15000,
            ),
          )
          .withAutomaticReconnect(
              retryDelays: [0, 1000, 2000, 5000, 10000]).build();
      _connection = connection;

      connection.on('ReceiveNotification', (args) {
        // Body is unused: a single tick lets the provider invalidate and the
        // next list fetch brings the new row in with its full shape.
        _updates.add(null);
      });

      connection.onreconnecting(({error}) {
        debugPrint('[NotificationsRealtime] reconnecting: $error');
      });
      connection.onreconnected(({connectionId}) async {
        if (!identical(_connection, connection)) return;
        if (!await _hasAuthToken()) {
          await disconnect();
          return;
        }
        _reconnectAttempt = 0;
        // A reconnect may have missed a few pushes; nudge the provider.
        _updates.add(null);
      });
      connection.onclose(({error}) {
        debugPrint('[NotificationsRealtime] closed: $error');
        if (!identical(_connection, connection)) return;
        _connection = null;
        _scheduleReconnect();
      });

      await connection.start();
      if (gen != _generation) {
        try {
          await connection.stop();
        } catch (_) {}
        return;
      }
      _reconnectAttempt = 0;
      debugPrint('[NotificationsRealtime] connected');
    } catch (e) {
      debugPrint('[NotificationsRealtime] connect failed: $e');
      if (gen != _generation) return;
      _connection = null;
      _scheduleReconnect();
    }
  }

  void _scheduleReconnect() {
    if (!_wanted || _reconnectTimer != null) return;
    final idx = _reconnectAttempt.clamp(0, _reconnectBackoffSeconds.length - 1);
    final delay = Duration(seconds: _reconnectBackoffSeconds[idx]);
    _reconnectAttempt++;
    _reconnectTimer = Timer(delay, () {
      _reconnectTimer = null;
      final id = _identity;
      if (_wanted && id != null) unawaited(connect(identity: id));
    });
  }

  Future<void> disconnect() async {
    _generation++;
    _identity = null;
    _connecting = false;
    _wanted = false;
    _reconnectTimer?.cancel();
    _reconnectTimer = null;
    _reconnectAttempt = 0;
    final connection = _connection;
    _connection = null;
    try {
      await connection?.stop();
    } catch (_) {}
  }
}
