import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:signalr_netcore/signalr_client.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/config/app_config.dart';

typedef CommandCallback = void Function(String commandType, int commandId);

/// Server-pushed location payload from TrackingHub.ReceiveLocationUpdate.
class LiveLocationUpdate {
  const LiveLocationUpdate({
    required this.vehicleId,
    required this.latitude,
    required this.longitude,
    required this.speed,
    required this.timestamp,
    this.heading,
    this.ignition,
    this.address,
    this.alarmType,
  });

  final int vehicleId;
  final double latitude;
  final double longitude;
  final double speed;
  final DateTime timestamp;
  final double? heading;
  final bool? ignition;
  final String? address;
  final String? alarmType;

  static LiveLocationUpdate? tryParse(dynamic raw) {
    if (raw is! Map) return null;
    final map = Map<String, dynamic>.from(raw);
    final vehicleId = (map['vehicleId'] as num?)?.toInt();
    final lat = (map['latitude'] as num?)?.toDouble();
    final lng = (map['longitude'] as num?)?.toDouble();
    if (vehicleId == null || lat == null || lng == null) return null;
    final tsRaw = map['timestamp'];
    DateTime ts;
    if (tsRaw is String) {
      ts = DateTime.tryParse(tsRaw)?.toUtc() ?? DateTime.now().toUtc();
    } else {
      ts = DateTime.now().toUtc();
    }
    return LiveLocationUpdate(
      vehicleId: vehicleId,
      latitude: lat,
      longitude: lng,
      speed: (map['speed'] as num?)?.toDouble() ?? 0,
      timestamp: ts,
      heading: (map['heading'] as num?)?.toDouble(),
      ignition: map['ignition'] as bool?,
      address: map['address'] as String?,
      alarmType: map['alarmType'] as String?,
    );
  }
}

class SignalRService {
  SignalRService._();
  static final instance = SignalRService._();

  HubConnection? _connection;
  final _statusController = StreamController<String>.broadcast();
  final _sosController = StreamController<void>.broadcast();
  final _locationController = StreamController<LiveLocationUpdate>.broadcast();
  String _lastStatus = 'disconnected';
  CommandCallback? _onCommand;
  int? _joinedVehicleId;

  /// Connection state only: connected / reconnecting / disconnected.
  Stream<String> get statusStream => _statusController.stream;

  /// Latest connection state, so a screen opened later starts correct
  /// (the status stream is broadcast and does not replay).
  String get currentStatus => _lastStatus;

  /// SOS alerts received on the vehicle group (kept out of [statusStream]).
  Stream<void> get sosAlerts => _sosController.stream;

  /// The vehicle group this connection follows, if any.
  int? get joinedVehicleId => _joinedVehicleId;

  void _emitStatus(String status) {
    _lastStatus = status;
    _statusController.add(status);
  }

  Stream<LiveLocationUpdate> get locationUpdates => _locationController.stream;

  String get _hubUrl => AppConfig.hubBaseUrl;

  static const _storage = FlutterSecureStorage();
  bool _wanted = false;
  Timer? _reconnectTimer;
  int _reconnectAttempt = 0;
  static const _reconnectBackoffSeconds = [2, 5, 10, 30, 60];

  Future<String> _currentToken() async =>
      (await AuthHeaderCache.accessToken(_storage)) ?? '';

  Future<bool> _hasAuthToken() async => (await _currentToken()).isNotEmpty;

  void _scheduleReconnect() {
    final onCommand = _onCommand;
    if (!_wanted || _reconnectTimer != null || onCommand == null) return;
    final idx = _reconnectAttempt.clamp(0, _reconnectBackoffSeconds.length - 1);
    _reconnectAttempt++;
    _reconnectTimer = Timer(Duration(seconds: _reconnectBackoffSeconds[idx]), () {
      _reconnectTimer = null;
      if (_wanted) unawaited(connect(onCommand, vehicleId: _joinedVehicleId));
    });
  }

  Future<void> connect(
    CommandCallback onCommand, {
    int? vehicleId,
  }) async {
    _onCommand = onCommand;
    _wanted = true;

    if (!await _hasAuthToken()) return;

    try {
      final previous = _connection;
      _connection = null;
      await previous?.stop();

      // accessTokenFactory re-reads the (possibly refreshed) token on every
      // reconnect; a token in the URL expired after 2 h and broke reconnects.
      _connection = HubConnectionBuilder()
          .withUrl(
        _hubUrl,
        options: HttpConnectionOptions(
          transport: HttpTransportType.WebSockets,
          accessTokenFactory: _currentToken,
          logMessageContent: kDebugMode,
          requestTimeout: 15000,
        ),
      )
          .withAutomaticReconnect(
              retryDelays: [0, 1000, 2000, 5000, 10000]).build();
      final connection = _connection!;

      _connection!.on('EngineCommand', (args) {
        if (args == null || args.isEmpty) return;
        final data = args[0] as Map<String, dynamic>?;
        if (data == null) return;
        final type = data['commandType'] as String? ?? '';
        final id = data['id'] as int? ?? 0;
        _onCommand?.call(type, id);
      });

      _connection!.on('ReceiveLocationUpdate', (args) {
        if (args == null || args.isEmpty) return;
        final update = LiveLocationUpdate.tryParse(args[0]);
        if (update != null) {
          _locationController.add(update);
        }
      });

      _connection!.on('ReceiveSosAlert', (args) {
        _sosController.add(null);
      });

      _connection!.onreconnecting(({error}) {
        _emitStatus('reconnecting');
      });

      _connection!.onreconnected(({connectionId}) async {
        if (!await _hasAuthToken()) {
          await disconnect();
          return;
        }
        _reconnectAttempt = 0;
        _emitStatus('connected');
        await _rejoinVehicleGroup();
      });

      _connection!.onclose(({error}) {
        // Ignore closes of a connection we already replaced/stopped on
        // purpose — rescheduling then would churn connections forever.
        if (!identical(_connection, connection)) return;
        _connection = null;
        _emitStatus('disconnected');
        _scheduleReconnect();
      });

      await _connection!.start();
      _reconnectAttempt = 0;
      _emitStatus('connected');
      if (vehicleId != null) {
        await joinVehicleGroup(vehicleId);
      }
    } catch (e) {
      debugPrint('[SignalR] connect failed: $e');
      _connection = null;
      _emitStatus('disconnected');
      _scheduleReconnect();
    }
  }

  Future<void> joinVehicleGroup(int vehicleId) async {
    if (_connection?.state != HubConnectionState.Connected) {
      _joinedVehicleId = vehicleId;
      return;
    }
    try {
      final previous = _joinedVehicleId;
      if (previous != null && previous != vehicleId) {
        await _connection!
            .invoke('LeaveVehicleGroup', args: <Object>[previous]);
      }
      await _connection!.invoke('JoinVehicleGroup', args: <Object>[vehicleId]);
      _joinedVehicleId = vehicleId;
    } catch (e) {
      if (kDebugMode) {
        debugPrint('JoinVehicleGroup failed: $e');
      }
    }
  }

  Future<void> _rejoinVehicleGroup() async {
    final id = _joinedVehicleId;
    if (id != null) await joinVehicleGroup(id);
  }

  Future<void> disconnect() async {
    _wanted = false;
    _reconnectTimer?.cancel();
    _reconnectTimer = null;
    _reconnectAttempt = 0;
    try {
      if (_joinedVehicleId != null &&
          _connection?.state == HubConnectionState.Connected) {
        await _connection!
            .invoke('LeaveVehicleGroup', args: <Object>[_joinedVehicleId!]);
      }
    } catch (_) {}
    final connection = _connection;
    _connection = null;
    try {
      await connection?.stop();
    } catch (_) {}
    _joinedVehicleId = null;
    _emitStatus('disconnected');
  }

  bool get isConnected => _connection?.state == HubConnectionState.Connected;
}
