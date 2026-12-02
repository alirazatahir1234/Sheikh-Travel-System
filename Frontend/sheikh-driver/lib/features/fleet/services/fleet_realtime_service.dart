import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:signalr_netcore/signalr_client.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/config/app_config.dart';
import '../domain/fleet_models.dart';

/// Staff/dispatcher realtime feed for fleet live map.
class FleetRealtimeService {
  FleetRealtimeService._();
  static final instance = FleetRealtimeService._();

  HubConnection? _connection;
  final _updates = StreamController<GpsPosition>.broadcast();
  final _status = StreamController<String>.broadcast();
  DateTime? _lastLocationAt;
  String _lastStatus = 'disconnected';
  int _locationCount = 0;

  Stream<GpsPosition> get locationUpdates => _updates.stream;
  Stream<String> get connectionStatus => _status.stream;
  DateTime? get lastLocationAt => _lastLocationAt;
  String get currentStatus => _lastStatus;
  bool get isConnected => _connection?.state == HubConnectionState.Connected;

  /// Account (`tenantId:userId`) the current connection belongs to.
  String? _identity;

  /// Bumped by [disconnect]; a connect started before it stops itself.
  int _generation = 0;

  @visibleForTesting
  String? get identity => _identity;

  @visibleForTesting
  bool get wantsConnection => _wanted;

  String get _hubUrl => AppConfig.hubBaseUrl;

  void _emitStatus(String status) {
    _lastStatus = status;
    _status.add(status);
  }

  static const _storage = FlutterSecureStorage();

  /// True between [connect] and [disconnect]; drives the manual reconnect
  /// loop that takes over after SignalR's own automatic retries give up.
  bool _wanted = false;
  Timer? _reconnectTimer;
  int _reconnectAttempt = 0;
  static const _reconnectBackoffSeconds = [2, 5, 10, 30, 60];

  Future<String> _currentToken() async =>
      (await AuthHeaderCache.accessToken(_storage)) ?? '';

  Future<bool> _hasAuthToken() async => (await _currentToken()).isNotEmpty;

  bool _connecting = false;

  /// Connects as [identity] (`tenantId:userId`). A connection that belongs
  /// to a different account is torn down first, so a new user never reuses
  /// the previous user's dispatcher socket.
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
    if (!await _hasAuthToken()) {
      if (gen == _generation) _emitStatus('no_token');
      return;
    }
    if (gen != _generation) return;

    try {
      debugPrint('[FleetRealtime] connecting to $_hubUrl');
      // The token is fetched on every (re)connect via accessTokenFactory, so
      // reconnects after the 2 h access-token expiry use the refreshed token
      // instead of the one baked into the URL at first connect.
      final connection = HubConnectionBuilder()
          .withUrl(
        _hubUrl,
        options: HttpConnectionOptions(
          transport: HttpTransportType.WebSockets,
          accessTokenFactory: _currentToken,
          logMessageContent: kDebugMode,
          // Default is 2 s, too short for negotiate on cellular.
          requestTimeout: 15000,
        ),
      )
          .withAutomaticReconnect(
              retryDelays: [0, 1000, 2000, 5000, 10000]).build();
      _connection = connection;

      connection.on('ReceiveLocationUpdate', (args) {
        if (args == null || args.isEmpty) return;
        final raw = args[0];
        if (raw is! Map) return;
        try {
          final pos = GpsPosition.fromJson(Map<String, dynamic>.from(raw));
          _lastLocationAt = DateTime.now();
          _locationCount++;
          if (kDebugMode && _locationCount % 25 == 1) {
            debugPrint(
              '[FleetRealtime] location updates applied=$_locationCount '
              'vehicle=${pos.vehicleId}',
            );
          }
          _updates.add(pos);
        } catch (e) {
          debugPrint('[FleetRealtime] bad payload: $e');
        }
      });

      connection.onreconnecting(({error}) {
        debugPrint('[FleetRealtime] reconnecting: $error');
        _emitStatus('reconnecting');
      });
      connection.onreconnected(({connectionId}) async {
        if (!identical(_connection, connection)) return;
        if (!await _hasAuthToken()) {
          await disconnect();
          return;
        }
        debugPrint('[FleetRealtime] reconnected id=$connectionId');
        _reconnectAttempt = 0;
        _emitStatus(await _joinDispatcher() ? 'connected' : 'degraded');
      });
      connection.onclose(({error}) {
        debugPrint('[FleetRealtime] closed: $error');
        // Drop the dead connection so connect() can build a new one. Closes
        // of a connection already replaced or stopped are ignored.
        if (!identical(_connection, connection)) return;
        _connection = null;
        _emitStatus('disconnected');
        _scheduleReconnect();
      });

      await connection.start();
      if (gen != _generation) {
        // Signed out (or switched account) while starting: drop it.
        try {
          await connection.stop();
        } catch (_) {}
        return;
      }
      final joined = await _joinDispatcher();
      _reconnectAttempt = 0;
      // 'degraded': the socket is up but the dispatcher group was refused,
      // so no positions will arrive — the HTTP poll must keep running.
      _emitStatus(joined ? 'connected' : 'degraded');
      debugPrint('[FleetRealtime] connected');
    } catch (e) {
      debugPrint('[FleetRealtime] connect failed: $e');
      if (gen != _generation) return;
      _connection = null;
      _emitStatus('disconnected');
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

  Future<bool> _joinDispatcher() async {
    try {
      await _connection?.invoke('JoinDispatcherGroup');
      debugPrint('[FleetRealtime] JoinDispatcherGroup ok');
      return true;
    } catch (e) {
      debugPrint('[FleetRealtime] JoinDispatcherGroup failed: $e');
      return false;
    }
  }

  Future<void> disconnect() async {
    _generation++;
    _identity = null;
    _connecting = false;
    _lastLocationAt = null;
    _locationCount = 0;
    _wanted = false;
    _reconnectTimer?.cancel();
    _reconnectTimer = null;
    _reconnectAttempt = 0;
    final connection = _connection;
    _connection = null;
    try {
      await connection?.stop();
    } catch (_) {}
    _emitStatus('disconnected');
  }
}
