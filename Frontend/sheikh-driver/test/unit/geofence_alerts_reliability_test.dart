import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/alerts/domain/gps_alert_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/widgets/geofence_distance.dart';
import 'package:sheikh_go_driver/features/gps_operator/domain/geofence_models.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_en.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_ur.dart';

GpsGeofenceItem _zone({
  String areaType = 'polygon',
  String? geoJson,
  bool appliesToAll = false,
  int vehicles = 0,
  int drivers = 0,
  int branches = 0,
  int departments = 0,
  double? corridorWidth,
}) =>
    GpsGeofenceItem(
      id: 1,
      name: 'Z',
      areaType: areaType,
      centerLat: 0,
      centerLng: 0,
      radiusMeters: 0,
      geoJson: geoJson,
      appliesToAll: appliesToAll,
      assignedVehicleCount: vehicles,
      driverCount: drivers,
      branchCount: branches,
      departmentCount: departments,
      corridorWidthMeters: corridorWidth,
    );

const _line =
    '{"type":"LineString","coordinates":[[74.30,31.50],[74.40,31.50],[74.40,31.60]]}';

void main() {
  final en = AppLocalizationsEn();

  group('save payload never wipes web assignments', () {
    test('edit with a failed assignments load sends null (key omitted)', () {
      final ids = geofenceVehicleIdsForSave(
        isEdit: true,
        load: GeofenceAssignmentsLoad.failed,
        selected: {},
      );
      expect(ids, isNull);
      final json = GeofenceDraft(
        name: 'Z',
        category: 'General',
        areaType: 'circle',
        vehicleIds: ids,
      ).toJson();
      expect(json.containsKey('vehicleIds'), isFalse);
    });

    test('edit with an unfinished load blocks Save and sends null', () {
      for (final load in [
        GeofenceAssignmentsLoad.notStarted,
        GeofenceAssignmentsLoad.loading,
      ]) {
        expect(
          geofenceSaveBlockedByAssignments(isEdit: true, load: load),
          isTrue,
        );
        expect(
          geofenceVehicleIdsForSave(isEdit: true, load: load, selected: {}),
          isNull,
        );
      }
      expect(
        geofenceSaveBlockedByAssignments(
          isEdit: true,
          load: GeofenceAssignmentsLoad.failed,
        ),
        isFalse,
      );
    });

    test('edit after a successful load sends the selection, [] included', () {
      expect(
        geofenceVehicleIdsForSave(
          isEdit: true,
          load: GeofenceAssignmentsLoad.loaded,
          selected: {},
        ),
        <int>[],
      );
      final json = GeofenceDraft(
        name: 'Z',
        category: 'General',
        areaType: 'circle',
        vehicleIds: geofenceVehicleIdsForSave(
          isEdit: true,
          load: GeofenceAssignmentsLoad.loaded,
          selected: {3},
        ),
      ).toJson();
      expect(json['vehicleIds'], [3]);
    });

    test('a new zone sends its selection and is never blocked', () {
      expect(
        geofenceSaveBlockedByAssignments(
          isEdit: false,
          load: GeofenceAssignmentsLoad.notStarted,
        ),
        isFalse,
      );
      expect(
        geofenceVehicleIdsForSave(
          isEdit: false,
          load: GeofenceAssignmentsLoad.notStarted,
          selected: {5},
        ),
        [5],
      );
    });
  });

  group('alert timestamps are UTC', () {
    test('a timestamp without Z is read as UTC, not phone-local', () {
      final e = GpsAlertEvent.fromJson({
        'id': 1,
        'vehicleId': 2,
        'timestamp': '2026-12-06T10:29:00',
        'acknowledgedAt': '2026-12-06T10:30:00',
      });
      expect(e.timestamp.isUtc, isTrue);
      expect(e.timestamp, DateTime.utc(2026, 12, 6, 10, 29));
      expect(e.acknowledgedAt, DateTime.utc(2026, 12, 6, 10, 30));
      expect(
        formatFreshness(e.timestamp, now: DateTime.utc(2026, 12, 6, 10, 34)),
        '5 min ago',
      );
    });

    test('explicit Z / offsets are kept; missing stays the epoch sentinel', () {
      expect(
        GpsAlertEvent.fromJson({'timestamp': '2026-12-06T15:29:00+05:00'})
            .timestamp,
        DateTime.utc(2026, 12, 6, 10, 29),
      );
      expect(
        GpsAlertEvent.fromJson(const {}).timestamp,
        DateTime.fromMillisecondsSinceEpoch(0, isUtc: true),
      );
    });

    test('formatFreshness uses the given language', () {
      final ur = AppLocalizationsUr();
      expect(formatFreshness(null, l10n: ur), ur.geofenceNoPosition);
      expect(formatFreshness(null), 'no position');
    });
  });

  group('corridors', () {
    test('LineString parses as a line, never as a ring', () {
      final line = parseGeofenceLine(_line);
      expect(line, hasLength(3));
      expect(line.first.lat, 31.50);
      expect(line.first.lng, 74.30);
      expect(parseGeofenceRing(_line), isEmpty);
      expect(
        parseGeofenceLine('{"type":"Feature","geometry":$_line}'),
        hasLength(3),
      );
      expect(geofenceShapePoints(_line), hasLength(3));
    });

    test('corridor is labelled Corridor, not Polygon', () {
      final z = _zone(areaType: 'corridor', geoJson: _line);
      expect(z.isCorridor, isTrue);
      expect(z.isPolygon, isFalse);
      expect(z.isCircle, isFalse);
      expect(geofenceShapeLabel(z, en), 'Corridor');
      expect(geofenceShapeLabel(_zone(), en), 'Polygon');
      expect(
        geofenceShapeLabel(_zone(areaType: 'rectangle'), en),
        'Rectangle',
      );
    });

    test('inside a corridor = within half its width of the line', () {
      final z = _zone(areaType: 'corridor', geoJson: _line, corridorWidth: 400);
      // ~100 m north of the first segment.
      expect(isInsideGeofence(31.5009, 74.35, z), isTrue);
      // ~1.1 km north of it.
      expect(isInsideGeofence(31.51, 74.35, z), isFalse);
      expect(
        isInsideGeofence(31.5009, 74.35,
            _zone(areaType: 'corridor', geoJson: _line)),
        isNull,
      );
    });

    test('new API fields parse, missing ones default to false/0/null', () {
      final z = GpsGeofenceItem.fromJson({
        'id': 1,
        'name': 'Route',
        'areaType': 'corridor',
        'geoJson': _line,
        'appliesToAll': true,
        'driverCount': 2,
        'branchCount': 1,
        'departmentCount': 3,
        'corridorWidthMeters': 250,
      });
      expect(z.appliesToAll, isTrue);
      expect(z.driverCount, 2);
      expect(z.branchCount, 1);
      expect(z.departmentCount, 3);
      expect(z.corridorWidthMeters, 250);
      final old = GpsGeofenceItem.fromJson({'id': 2, 'areaType': 'circle'});
      expect(old.appliesToAll, isFalse);
      expect(old.driverCount + old.branchCount + old.departmentCount, 0);
      expect(old.corridorWidthMeters, isNull);
    });
  });

  group('coverage text', () {
    test('all vehicles wins over counts', () {
      final z = _zone(appliesToAll: true, branches: 2);
      expect(geofenceCoverageParts(z, en), ['All vehicles']);
      expect(geofenceIsUnassigned(z), isFalse);
    });

    test('branches, departments and drivers are listed', () {
      final z = _zone(vehicles: 1, branches: 2, departments: 1, drivers: 3);
      expect(
        geofenceCoverageParts(z, en),
        ['1 vehicle', '2 branches', '1 department', '3 drivers'],
      );
      expect(
        geofenceCoverageParts(z, en, includeVehicles: false),
        ['2 branches', '1 department', '3 drivers'],
      );
      expect(geofenceIsUnassigned(z), isFalse);
      expect(geofenceIsUnassigned(_zone(drivers: 1)), isFalse);
    });

    test('warn only when nothing at all is assigned', () {
      expect(geofenceCoverageParts(_zone(), en), isEmpty);
      expect(geofenceIsUnassigned(_zone()), isTrue);
      expect(
        geofenceIsUnassigned(_zone(vehicles: 2), includeVehicles: false),
        isTrue,
      );
    });

    test('driver assignments get a label, not an id', () {
      expect(
        const GeofenceAssignment(id: 9).label,
        'Driver assignment',
      );
      expect(
        const GeofenceAssignment(id: 9, driverId: 4, driverName: 'Imran').label,
        'Imran',
      );
      expect(
        const GeofenceAssignment(id: 9, branchName: 'Lahore').label,
        'Branch: Lahore',
      );
    });
  });

  test('radius slider reaches 50 km and keeps 10 km exact', () {
    expect(geofenceSliderToRadius(1), geofenceMaxRadiusMeters);
    expect(geofenceSliderToRadius(0), geofenceMinRadiusMeters);
    expect(geofenceSliderToRadius(geofenceRadiusToSlider(10000)), 10000);
    expect(geofenceRadiusToSlider(10000), lessThan(1));
  });

  test('zone colour parses #RRGGBB', () {
    expect(parseGeofenceColor('#0f766e')?.toARGB32(), 0xFF0F766E);
    expect(parseGeofenceColor('nope'), isNull);
  });
}
