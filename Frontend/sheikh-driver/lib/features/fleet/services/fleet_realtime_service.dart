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

  Future<void> connect() async {
    _wanted = true;
    final state = _connection?.state;
    if (_connecting ||
        state == HubConnectionState.Connected ||
        state == HubConnectionState.Connecting ||
        state == HubConnectionState.Reconnecting) {
      return;
    }
    _connecting = true;
    try {
      await _connectOnce();
    } finally {
      _connecting = false;
    }
  }

  Future<void> _connectOnce() async {
    if (!await _hasAuthToken()) {
      _emitStatus('no_token');
      return;
    }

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
      final joined = await _joinDispatcher();
      _reconnectAttempt = 0;
      // 'degraded': the socket is up but the dispatcher group was refused,
      // so no positions will arrive — the HTTP poll must keep running.
      _emitStatus(joined ? 'connected' : 'degraded');
      debugPrint('[FleetRealtime] connected');
    } catch (e) {
      debugPrint('[FleetRealtime] connect failed: $e');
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
      if (_wanted) unawaited(connect());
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
