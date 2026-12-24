import 'package:dio/dio.dart';
import 'package:sheikh_go_driver/features/alerts/data/gps_alerts_api.dart';
import 'package:sheikh_go_driver/features/alerts/domain/alert_display.dart';
import 'package:sheikh_go_driver/features/alerts/domain/gps_alert_models.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner_inbox_notifier.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_status.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/sos_dispatch/domain/sos_event.dart';

/// Shared made-up data for the owner screen tests. No real names or plates.

const ownerPermissions = [
  FleetPermissions.gpsView,
  FleetPermissions.vehicleView,
  FleetPermissions.driverView,
  FleetPermissions.maintenanceView,
  FleetPermissions.guardianView,
  FleetPermissions.gpsAlertView,
  FleetPermissions.gpsAlertAcknowledge,
  FleetPermissions.gpsAlertResolve,
];

FleetSession ownerSession({
  List<String> roles = const [FleetRole.owner],
  List<String> permissions = ownerPermissions,
  int userId = 1,
}) =>
    FleetSession(
      accessToken: 't',
      refreshToken: 'r',
      userId: userId,
      tenantId: 1,
      displayName: 'Test Owner',
      roles: roles,
      permissions: permissions,
      authMode: AuthMode.staff,
    );

/// A tracked vehicle, last heard [age] ago; the status follows from the rest,
/// exactly as in the app.
FleetVehicleLocation car(
  int id, {
  String? plate,
  String name = 'Test Van',
  double speed = 0,
  bool? ignition = false,
  Duration age = const Duration(seconds: 20),
  bool tracker = true,
  bool everSeen = true,
  String? alarm,
  String? driver = 'Test Driver',
  String? phone = '03000000000',
  String? address = 'Main Road, Test City',
  DateTime? now,
}) {
  final at = tracker && everSeen ? (now ?? DateTime.now()).subtract(age) : null;
  final gps = tracker && everSeen;
  return FleetVehicleLocation(
    vehicleId: id,
    vehicleName: name,
    registrationNumber: plate ?? 'TST-$id',
    status: tracker && !everSeen
        ? FleetTrackStatus.neverSeen
        : resolveFleetStatus(
            speed: speed,
            ignition: ignition,
            lastUpdated: at,
            hasGps: gps,
            alarmType: alarm,
            now: now,
          ),
    latitude: gps ? 31.5 + id / 100 : null,
    longitude: gps ? 74.3 + id / 100 : null,
    lastUpdated: at,
    speed: speed,
    ignition: ignition,
    hasGps: gps,
    alarmType: alarm,
    driverName: driver,
    driverPhone: phone,
    address: gps ? address : null,
  );
}

GpsAlertEvent alertRow(
  int id,
  String type, {
  int vehicle = 1,
  String severity = 'high',
  String status = 'active',
  bool acknowledged = false,
  double speed = 0,
  String message = '',
  String? zone,
  String? driver,
  DateTime? at,
}) =>
    GpsAlertEvent(
      id: id,
      vehicleId: vehicle,
      registrationNumber: 'TST-$vehicle',
      eventType: type,
      latitude: 31.5,
      longitude: 74.3,
      speed: speed,
      message: message,
      timestamp: at ?? DateTime.now(),
      isAcknowledged: acknowledged,
      severity: severity,
      status: status,
      geofenceName: zone,
      driverName: driver,
    );

SosEvent sosCall(
  int id, {
  int? vehicle = 1,
  int? driverId = 5,
  String driver = 'Test Driver',
  String? phone = '03000000000',
  String status = 'Open',
  DateTime? at,
}) =>
    SosEvent(
      id: id,
      createdAt: at ?? DateTime.now(),
      status: status,
      driverName: driver,
      driverId: driverId,
      driverPhone: phone,
      vehicleId: vehicle,
    );

/// Answers like the server: filters by type, severity and "unacknowledged
/// only". `status: 'open'` finds nothing, as on servers without that filter.
class FakeAlertsApi extends GpsAlertsApi {
  FakeAlertsApi([this.rows = const []]) : super(Dio());

  List<GpsAlertEvent> rows;
  bool fail = false;

  /// Only the closing of alerts is refused.
  bool refuse = false;
  int calls = 0;
  final acknowledged = <List<int>>[];
  final resolved = <int>[];

  @override
  Future<List<GpsAlertEvent>> listEvents({
    String? eventType,
    String? severity,
    String? severityGroup,
    String? status,
    String? readState,
    String? datePreset,
    String? search,
    String? sort,
    int? vehicleId,
    int? driverId,
    int? geofenceId,
    bool? unacknowledgedOnly,
    int? page,
    int? pageSize,
  }) async {
    calls++;
    if (fail) throw DioException(requestOptions: RequestOptions());
    final all = [
      for (final e in rows)
        if ((eventType == null ||
                normalizeAlertEventType(e.eventType) ==
                    normalizeAlertEventType(eventType)) &&
            (severity == null || e.severity == severity) &&
            (status == null || e.status == status) &&
            (unacknowledgedOnly != true || !e.isAcknowledged))
          e,
    ];
    final size = pageSize ?? all.length;
    return all.skip(((page ?? 1) - 1) * size).take(size).toList();
  }

  @override
  Future<int> bulkAcknowledge(List<int> ids) async {
    if (fail) throw DioException(requestOptions: RequestOptions());
    acknowledged.add(ids);
    return ids.length;
  }

  @override
  Future<void> resolve(int id, {String? notes}) async {
    if (fail || refuse) throw DioException(requestOptions: RequestOptions());
    resolved.add(id);
  }
}

/// Shows [vehicles] without any network.
class FakeFleetHub extends FleetHubNotifier {
  FakeFleetHub(this.vehicles, {this.error});

  final List<FleetVehicleLocation> vehicles;
  final String? error;
  int refreshes = 0;

  @override
  Future<FleetHubState> build() async => FleetHubState(
        locations: vehicles,
        kpis: deriveFleetKpisFromLocations(vehicles),
        loadError: error,
      );

  @override
  Future<void> refresh() async => refreshes++;

  @override
  Future<void> refreshQuiet() async => refreshes++;
}

/// A fixed list; remembers what was closed.
class FakeInbox extends OwnerInboxNotifier {
  FakeInbox(this.initial, {this.canClose = true, this.resolves = true});

  final OwnerInboxState initial;
  final bool canClose;
  final bool resolves;
  final resolvedKeys = <String>[];
  final acknowledgedKeys = <String>[];
  final undoneKeys = <String>[];
  int refreshes = 0;

  @override
  OwnerInboxState build() => initial;

  @override
  Future<void> refresh() async => refreshes++;

  @override
  bool canFinish(InboxCard card) => canClose && card.done != InboxDone.none;

  @override
  Future<bool> resolve(InboxCard card) async {
    resolvedKeys.add(card.key);
    if (resolves) _hide(card.key);
    return resolves;
  }

  @override
  Future<DoneResult> acknowledge(InboxCard card) async {
    acknowledgedKeys.add(card.key);
    _hide(card.key);
    return DoneResult.saved;
  }

  @override
  void undo(InboxCard card) {
    undoneKeys.add(card.key);
    state = initial;
  }

  void _hide(String key) => state = OwnerInboxState(
        cards: [
          for (final c in state.cards)
            if (c.key != key) c,
        ],
        failed: state.failed,
        more: state.more,
      );
}
