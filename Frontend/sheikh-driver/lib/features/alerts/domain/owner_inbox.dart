import 'dart:math' as math;

import '../../../core/l10n/owner_time.dart';
import '../../compliance/domain/compliance_models.dart';
import '../../fleet/domain/fleet_models.dart';
import '../../fleet/domain/vehicle_group.dart';
import '../../guardian_ai/data/theft_alerts_api.dart';
import '../../maintenance/domain/maintenance_models.dart';
import '../../sos_dispatch/domain/sos_event.dart';
import 'alert_display.dart';
import 'gps_alert_models.dart';

/// What needs the owner, as cards. One card is one thing: Home, Alerts, the
/// tab badge and the Notifications screen all count these cards, so the
/// number is the same everywhere. Rules only, no widgets and no network.

enum InboxKind {
  sos,
  theft,
  powerCut,
  tow,
  tamper,
  urgent,
  noSignal,
  tooFast,
  hardBraking,
  hardAcceleration,
  leftZone,
  zone,
  lowBattery,
  vehicleAlert,
  service,
  papers,

  /// Engine switched on or off today. Alerts screen only, never counted.
  engine,
}

/// How a card is closed.
enum InboxDone {
  /// Asks first, then resolves (SOS, power cut, tow, tamper).
  resolve,

  /// Marks as seen, with Undo (speed, braking, zones, battery).
  acknowledge,

  /// Closes by itself when the cause is gone, or on its own screen.
  none,
}

/// Where a part of the list comes from, for "Could not check: …".
enum InboxSource { sos, alerts, security, vehicles, service, papers }

class InboxCard {
  const InboxCard({
    required this.key,
    required this.kind,
    this.done = InboxDone.none,
    this.type,
    this.vehicleIds = const {},
    this.plate,
    this.company,
    this.driverId,
    this.driverName,
    this.driverPhone,
    this.time,
    this.count = 1,
    this.alertIds = const [],
    this.sosIds = const [],
    this.speed,
    this.limit,
    this.zone,
    this.place,
    this.latitude,
    this.longitude,
    this.dueDate,
    this.ended = 0,
    this.endingSoon = 0,
    this.events = const [],
  });

  /// Same thing, same key, across refreshes.
  final String key;
  final InboxKind kind;
  final InboxDone done;

  /// Alert type as the server names it, for the wording of [InboxKind.zone],
  /// [InboxKind.vehicleAlert] and [InboxKind.urgent].
  final String? type;
  final Set<int> vehicleIds;
  final String? plate;
  final String? company;
  final int? driverId;
  final String? driverName;
  final String? driverPhone;

  /// Newest event in the card. For [InboxKind.noSignal]: the last signal.
  final DateTime? time;

  /// Events in the card; vehicles for "6 vehicles have no signal"; services
  /// for "12 services are late".
  final int count;

  /// GPS alerts to acknowledge or resolve.
  final List<int> alertIds;

  /// Driver-app SOS calls to resolve.
  final List<int> sosIds;
  final double? speed;
  final double? limit;
  final String? zone;

  /// Address, when known.
  final String? place;
  final double? latitude;
  final double? longitude;

  /// [InboxKind.service]: the oldest missed date.
  final DateTime? dueDate;

  /// [InboxKind.papers].
  final int ended;
  final int endingSoon;

  /// The alerts behind a card with several, newest first.
  final List<GpsAlertEvent> events;

  /// Set when the card is about one vehicle.
  int? get vehicleId => vehicleIds.length == 1 ? vehicleIds.first : null;
}

/// Raw rows the cards are built from.
class InboxRows {
  const InboxRows({
    this.sos = const [],
    this.alerts = const [],
    this.thefts = const [],
    this.fleet = const [],
    this.services = const [],
    this.overdueServices = 0,
    this.papers = const [],
  });

  final List<SosEvent> sos;

  /// Any mix of alert lists; the same alert may be in more than one.
  final List<GpsAlertEvent> alerts;
  final List<TheftAlert> thefts;
  final List<FleetVehicleLocation> fleet;
  final List<UpcomingServiceItem> services;

  /// The server's own count; its list stops at ten.
  final int overdueServices;
  final List<ComplianceDocument> papers;
}

/// Papers this close to their end date are worth a card.
const kPaperSoonDays = 30;

/// The server never lists more services than this.
const _serviceListLimit = 10;

/// More silent vehicles than this become one card.
const _noSignalSeparate = 2;

/// Kind of an alert row; null for rows an owner has nothing to do with here
/// (online/offline come from the vehicles themselves, engine on/off and zone
/// entry are information).
InboxKind? inboxKindOf(GpsAlertEvent e) {
  final type = normalizeAlertEventType(e.eventType);
  switch (type) {
    case 'vehicle_offline' ||
          'online' ||
          'gps_lost' ||
          'ignition_on' ||
          'ignition_off' ||
          'geofence_enter':
      return null;
    case 'sos':
      return InboxKind.sos;
    case 'power_cut':
      return InboxKind.powerCut;
    case 'tow' || 'towing':
      return InboxKind.tow;
    case 'tamper' || 'tampering' || 'device_tamper':
      return InboxKind.tamper;
    case 'speed_exceeded' || 'geofence_overspeed':
      return InboxKind.tooFast;
    case 'harsh_braking':
      return InboxKind.hardBraking;
    case 'harsh_acceleration':
      return InboxKind.hardAcceleration;
    case 'low_battery':
      return InboxKind.lowBattery;
    case 'geofence_exit' || 'geofence_after_hours_exit':
      return InboxKind.leftZone;
  }
  if (type.startsWith('geofence')) return InboxKind.zone;
  if (e.severity.toLowerCase() == 'critical') return InboxKind.urgent;
  return InboxKind.vehicleAlert;
}

InboxDone _doneFor(InboxKind kind, GpsAlertEvent e) => switch (kind) {
      InboxKind.sos ||
      InboxKind.powerCut ||
      InboxKind.tow ||
      InboxKind.tamper ||
      InboxKind.urgent =>
        InboxDone.resolve,
      // "Left at night" and "did not arrive" are critical on the server.
      _ => e.severity.toLowerCase() == 'critical'
          ? InboxDone.resolve
          : InboxDone.acknowledge,
    };

/// Raised together with a Guardian theft alert, so shown as part of it.
const _theftSigns = {InboxKind.powerCut, InboxKind.tow, InboxKind.tamper};

/// Same kind, vehicle and day is one card. Kinds that hold several server
/// types keep those apart.
String _groupKey(InboxKind kind, GpsAlertEvent e) {
  final mixed = kind == InboxKind.zone ||
      kind == InboxKind.vehicleAlert ||
      kind == InboxKind.urgent;
  final type = mixed ? '-${normalizeAlertEventType(e.eventType)}' : '';
  return '${kind.name}$type:${e.vehicleId}:${_dayOf(e.timestamp)}';
}

/// Still waiting for the owner. An SOS or power cut that somebody has only
/// acknowledged is still open: it stays until it is resolved.
bool _waiting(GpsAlertEvent e, InboxDone done) =>
    e.isOpen && (done == InboxDone.resolve || !e.isAcknowledged);

String _dayOf(DateTime t) {
  final l = t.toLocal();
  return '${l.year}-${l.month}-${l.day}';
}

String? _text(String? s) {
  final t = s?.trim() ?? '';
  return t.isEmpty ? null : t;
}

String? _plateOf(FleetVehicleLocation v) =>
    _text(v.registrationNumber) ?? _text(v.vehicleName);

/// The to-do list, most urgent first.
List<InboxCard> buildInbox(InboxRows rows, {DateTime? now}) {
  final clock = now ?? DateTime.now();
  final fleet = {for (final v in rows.fleet) v.vehicleId: v};

  final sosAlerts = <GpsAlertEvent>[];
  final groups = <String, List<GpsAlertEvent>>{};
  final kinds = <String, (InboxKind, InboxDone)>{};
  // By id: the same alert can be in two of the lists.
  for (final e in {for (final e in rows.alerts) e.id: e}.values) {
    final kind = inboxKindOf(e);
    if (kind == null) continue;
    final done = _doneFor(kind, e);
    if (!_waiting(e, done)) continue;
    if (kind == InboxKind.sos) {
      sosAlerts.add(e);
      continue;
    }
    final key = '${done.name}:${_groupKey(kind, e)}';
    (groups[key] ??= []).add(e);
    kinds[key] = (kind, done);
  }

  final cards = <InboxCard>[
    ..._sosCards(rows.sos.where((e) => e.isOpen), sosAlerts, fleet),
  ];

  // A theft alert and the power cut (or tow) that raised it are one thing.
  final theftByVehicle = <int, List<TheftAlert>>{};
  for (final t in rows.thefts) {
    (theftByVehicle[t.vehicleId] ??= []).add(t);
  }
  for (final e in theftByVehicle.entries) {
    final newest = e.value.reduce((a, b) => b.time.isAfter(a.time) ? b : a);
    final v = fleet[e.key];
    cards.add(
      InboxCard(
        key: 'theft:${e.key}',
        kind: InboxKind.theft,
        vehicleIds: {if (e.key != 0) e.key},
        plate: _text(newest.plate) ?? (v == null ? null : _plateOf(v)),
        company: _text(v?.companyName),
        driverName: _text(v?.driverName),
        driverPhone: _text(v?.driverPhone),
        time: newest.time,
        count: e.value.length,
        place: _text(v?.address),
        latitude: v?.latitude,
        longitude: v?.longitude,
      ),
    );
  }

  for (final e in groups.entries) {
    final (kind, done) = kinds[e.key]!;
    final vehicleId = e.value.first.vehicleId;
    if (_theftSigns.contains(kind) && theftByVehicle.containsKey(vehicleId)) {
      continue;
    }
    cards.add(_alertCard(e.key, kind, done, e.value, fleet[vehicleId]));
  }

  cards
    ..addAll(_noSignalCards(rows.fleet, clock))
    ..addAll(_serviceCards(rows, clock));
  final papers = _papersCard(rows.papers, clock);
  if (papers != null) cards.add(papers);

  return _sorted(cards);
}

/// Alerts already dealt with, newest first, grouped the same way.
List<InboxCard> buildDoneCards({
  required List<SosEvent> sos,
  required List<GpsAlertEvent> alerts,
  List<FleetVehicleLocation> fleet = const [],
}) {
  final byId = {for (final v in fleet) v.vehicleId: v};
  final groups = <String, List<GpsAlertEvent>>{};
  final kinds = <String, InboxKind>{};
  for (final e in {for (final e in alerts) e.id: e}.values) {
    final kind = inboxKindOf(e);
    if (kind == null || _waiting(e, _doneFor(kind, e))) continue;
    final key = 'done:${_groupKey(kind, e)}';
    (groups[key] ??= []).add(e);
    kinds[key] = kind;
  }
  return [
    for (final e in sos.where((e) => !e.isOpen))
      _sosCard('done:sos:${e.id}', [e], const [], byId[e.vehicleId]),
    for (final e in groups.entries)
      _alertCard(
        e.key,
        kinds[e.key]!,
        InboxDone.none,
        e.value,
        byId[e.value.first.vehicleId],
      ),
  ]..sort((a, b) => b.time!.compareTo(a.time!));
}

/// Engine on/off per vehicle, most switches first. Information only.
List<InboxCard> buildEngineCards(List<GpsAlertEvent> ignition) {
  final byVehicle = <int, List<GpsAlertEvent>>{};
  for (final e in {for (final e in ignition) e.id: e}.values) {
    final t = normalizeAlertEventType(e.eventType);
    if (t != 'ignition_on' && t != 'ignition_off') continue;
    (byVehicle[e.vehicleId] ??= []).add(e);
  }
  return [
    for (final e in byVehicle.entries)
      _alertCard(
        'engine:${e.key}',
        InboxKind.engine,
        InboxDone.none,
        e.value,
        null,
      ),
  ]..sort((a, b) => b.count.compareTo(a.count));
}

/// One card per vehicle with an open SOS, whichever button raised it. All
/// open calls of that vehicle go into it, so Done clears it for good.
List<InboxCard> _sosCards(
  Iterable<SosEvent> calls,
  List<GpsAlertEvent> alerts,
  Map<int, FleetVehicleLocation> fleet,
) {
  final callsBy = <String, List<SosEvent>>{};
  final alertsBy = <String, List<GpsAlertEvent>>{};
  for (final e in calls) {
    final key = e.vehicleId != null
        ? 'sos:v${e.vehicleId}'
        : e.driverId != null
            ? 'sos:d${e.driverId}'
            : 'sos:e${e.id}';
    (callsBy[key] ??= []).add(e);
  }
  for (final e in alerts) {
    (alertsBy['sos:v${e.vehicleId}'] ??= []).add(e);
  }
  return [
    for (final key in {...callsBy.keys, ...alertsBy.keys})
      _sosCard(
        key,
        callsBy[key] ?? const [],
        alertsBy[key] ?? const [],
        fleet[callsBy[key]?.first.vehicleId ?? alertsBy[key]?.first.vehicleId],
      ),
  ];
}

InboxCard _sosCard(
  String key,
  List<SosEvent> calls,
  List<GpsAlertEvent> alerts,
  FleetVehicleLocation? v,
) {
  final call = calls.isEmpty
      ? null
      : calls.reduce((a, b) => b.createdAt.isAfter(a.createdAt) ? b : a);
  final alert = alerts.isEmpty
      ? null
      : alerts.reduce((a, b) => b.timestamp.isAfter(a.timestamp) ? b : a);
  final vehicleId = call?.vehicleId ?? alert?.vehicleId;
  // Who pressed it, not whoever has the vehicle now. The server writes the
  // driver down at that moment; none there means nobody had the vehicle.
  final name = _text(call?.driverName) ?? _text(alert?.driverName);
  final times = [
    if (call != null) call.createdAt,
    if (alert != null) alert.timestamp,
  ];
  final alertHasSpot = alert != null && alert.latitude != 0;
  return InboxCard(
    key: key,
    kind: InboxKind.sos,
    done: InboxDone.resolve,
    vehicleIds: {if (vehicleId != null) vehicleId},
    plate: v != null
        ? _plateOf(v)
        : (alert == null
            ? null
            : _text(alert.registrationNumber) ?? _text(alert.vehicleName)),
    company: _text(v?.companyName),
    driverId: call?.driverId ?? alert?.driverId,
    driverName: name,
    driverPhone: _text(call?.driverPhone) ?? _phoneOf(name, v),
    time: times.reduce((a, b) => b.isAfter(a) ? b : a),
    count: calls.length + alerts.length,
    alertIds: [for (final e in alerts) e.id],
    sosIds: [for (final e in calls) e.id],
    place: _text(v?.address),
    latitude:
        v?.latitude ?? call?.latitude ?? (alertHasSpot ? alert.latitude : null),
    longitude: v?.longitude ??
        call?.longitude ??
        (alertHasSpot ? alert.longitude : null),
  );
}

/// The vehicle's phone number, only when it belongs to [driver]: calling the
/// person who has the vehicle now about somebody else's alert is worse than
/// no button.
String? _phoneOf(String? driver, FleetVehicleLocation? v) {
  if (v == null ||
      driver?.toLowerCase() != _text(v.driverName)?.toLowerCase()) {
    return null;
  }
  return driver == null ? null : _text(v.driverPhone);
}

InboxCard _alertCard(
  String key,
  InboxKind kind,
  InboxDone done,
  List<GpsAlertEvent> events,
  FleetVehicleLocation? v,
) {
  final newest =
      events.reduce((a, b) => b.timestamp.isAfter(a.timestamp) ? b : a);
  double? speed;
  double? limit;
  if (kind == InboxKind.tooFast) {
    final top = events.reduce((a, b) => b.speed > a.speed ? b : a);
    speed = top.speed > 0 ? top.speed : null;
    limit = parseSpeedLimitFromMessage(top.message);
    if (limit != null && speed != null && limit >= speed) limit = null;
  }
  final driver = _text(newest.driverName);
  return InboxCard(
    key: key,
    kind: kind,
    done: done,
    type: normalizeAlertEventType(newest.eventType),
    vehicleIds: {newest.vehicleId},
    plate: _text(newest.registrationNumber) ??
        _text(newest.vehicleName) ??
        (v == null ? null : _plateOf(v)),
    company: _text(v?.companyName),
    driverId: newest.driverId,
    driverName: driver,
    driverPhone: _phoneOf(driver, v),
    time: newest.timestamp,
    count: events.length,
    alertIds: [for (final e in events) e.id],
    events: events.length == 1
        ? const []
        : ([...events]..sort((a, b) => b.timestamp.compareTo(a.timestamp))),
    speed: speed,
    limit: limit,
    zone: _text(newest.geofenceName),
    latitude: newest.latitude == 0 ? null : newest.latitude,
    longitude: newest.latitude == 0 ? null : newest.longitude,
  );
}

/// Vehicles whose tracker went silent. A tracker that never sent anything is
/// left out: its card could never close.
List<InboxCard> _noSignalCards(List<FleetVehicleLocation> fleet, DateTime now) {
  final silent = [
    for (final v in fleet)
      if (v.hasGps &&
          v.lastUpdated != null &&
          vehicleGroupOf(v, now: now) == VehicleGroup.noSignal)
        v,
  ];
  if (silent.length > _noSignalSeparate) {
    return [
      InboxCard(
        key: 'nosignal',
        kind: InboxKind.noSignal,
        vehicleIds: {for (final v in silent) v.vehicleId},
        count: silent.length,
      ),
    ];
  }
  return [
    for (final v in silent)
      InboxCard(
        key: 'nosignal:${v.vehicleId}',
        kind: InboxKind.noSignal,
        vehicleIds: {v.vehicleId},
        plate: _plateOf(v),
        company: _text(v.companyName),
        driverName: _text(v.driverName),
        driverPhone: _text(v.driverPhone),
        time: v.lastUpdated,
        place: _text(v.address),
        latitude: v.latitude,
        longitude: v.longitude,
      ),
  ];
}

List<InboxCard> _serviceCards(InboxRows rows, DateTime now) {
  final late = [
    for (final s in rows.services)
      if (s.dueDate != null && daysUntil(s.dueDate!, now: now) < 0) s,
  ];
  // The list has the oldest dates first. Only when all of it is late can there
  // be more, and the server's own count is of vehicles.
  final vehicles = {for (final s in late) s.vehicleId};
  if (late.length >= _serviceListLimit &&
      rows.overdueServices > vehicles.length) {
    return [
      InboxCard(
        key: 'service',
        kind: InboxKind.service,
        vehicleIds: vehicles,
        count: math.max(rows.overdueServices, late.length),
      ),
    ];
  }
  final byVehicle = <int, List<UpcomingServiceItem>>{};
  for (final s in late) {
    (byVehicle[s.vehicleId] ??= []).add(s);
  }
  return [
    for (final e in byVehicle.entries)
      InboxCard(
        key: 'service:${e.key}',
        kind: InboxKind.service,
        vehicleIds: {e.key},
        plate: _text(e.value.first.vehicleRegistration) ??
            _text(e.value.first.vehicleName),
        count: e.value.length,
        dueDate: e.value
            .map((s) => s.dueDate!)
            .reduce((a, b) => b.isBefore(a) ? b : a),
      ),
  ];
}

InboxCard? _papersCard(List<ComplianceDocument> papers, DateTime now) {
  var ended = 0;
  var soon = 0;
  for (final p in papers) {
    // The date decides; the stored status can be older than the date.
    final days =
        p.expiryDate == null ? null : daysUntil(p.expiryDate!, now: now);
    if (days == null ? p.isExpired : days < 0) {
      ended++;
    } else if (days == null ? p.isExpiring : days <= kPaperSoonDays) {
      soon++;
    }
  }
  if (ended + soon == 0) return null;
  return InboxCard(
    key: 'papers',
    kind: InboxKind.papers,
    count: ended + soon,
    ended: ended,
    endingSoon: soon,
  );
}

int _rank(InboxCard c) => switch (c.kind) {
      InboxKind.sos => 0,
      InboxKind.theft => 1,
      InboxKind.noSignal => 3,
      InboxKind.service => 5,
      InboxKind.papers => 6,
      InboxKind.engine => 7,
      _ => c.done == InboxDone.resolve ? 2 : 4, // urgent alerts, others
    };

List<InboxCard> _sorted(List<InboxCard> cards) {
  final old = DateTime.fromMillisecondsSinceEpoch(0);
  return cards
    ..sort((a, b) {
      final r = _rank(a).compareTo(_rank(b));
      if (r != 0) return r;
      if (a.kind == InboxKind.service) {
        // Longest late first.
        return (a.dueDate ?? old).compareTo(b.dueDate ?? old);
      }
      final t = (b.time ?? old).compareTo(a.time ?? old);
      return t != 0 ? t : a.key.compareTo(b.key);
    });
}
