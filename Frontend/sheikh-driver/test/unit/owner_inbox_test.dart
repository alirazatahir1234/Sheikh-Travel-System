import 'package:flutter/widgets.dart' show Locale;
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/l10n/l10n.dart';
import 'package:sheikh_go_driver/core/l10n/owner_time.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner/inbox_words.dart';
import 'package:sheikh_go_driver/features/compliance/domain/compliance_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_status.dart';
import 'package:sheikh_go_driver/features/fleet/domain/vehicle_group.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/owner/vehicle_words.dart';
import 'package:sheikh_go_driver/features/guardian_ai/data/theft_alerts_api.dart';
import 'package:sheikh_go_driver/features/maintenance/domain/maintenance_models.dart';

import '../helpers/owner_fakes.dart';

void main() {
  final now = DateTime(2026, 6, 15, 14);
  final en = lookupAppLocalizations(const Locale('en'));

  UpcomingServiceItem service(int vehicle, int dueInDays) =>
      UpcomingServiceItem(
        vehicleId: vehicle,
        vehicleName: 'Test Van',
        vehicleRegistration: 'TST-$vehicle',
        serviceType: 'Oil change',
        priority: 'High',
        dueDate: DateTime(2026, 6, 15 + dueInDays),
      );

  ComplianceDocument paper(int id, int endsInDays, {String status = 'Valid'}) =>
      ComplianceDocument(
        id: id,
        entityType: 'Vehicle',
        documentType: 'Permit',
        status: status,
        expiryDate: DateTime(2026, 6, 15 + endsInDays),
      );

  group('SOS', () {
    test('an acknowledged SOS is still shown', () {
      final cards = buildInbox(
        InboxRows(
          alerts: [
            alertRow(1, 'sos',
                severity: 'critical',
                acknowledged: true,
                status: 'acknowledged',
                at: now),
          ],
        ),
        now: now,
      );
      expect(cards.single.kind, InboxKind.sos);
      expect(cards.single.done, InboxDone.resolve);
    });

    test('app and tracker SOS of one vehicle are one card with every id', () {
      final cards = buildInbox(
        InboxRows(
          sos: [sosCall(7, at: now)],
          alerts: [
            alertRow(1, 'sos', severity: 'critical', at: now),
            alertRow(2, 'sos',
                severity: 'critical',
                at: now.subtract(const Duration(days: 2))),
            alertRow(3, 'sos', severity: 'critical', vehicle: 2, at: now),
          ],
        ),
        now: now,
      );
      expect(cards, hasLength(2));
      final first = cards.firstWhere((c) => c.vehicleId == 1);
      expect(first.sosIds, [7]);
      expect(first.alertIds.toSet(), {1, 2});
    });

    test('an SOS call without a vehicle still shows', () {
      final cards = buildInbox(
        InboxRows(sos: [sosCall(7, vehicle: null, at: now)]),
        now: now,
      );
      expect(cards.single.driverName, 'Test Driver');
      expect(cards.single.vehicleId, isNull);
    });

    test('resolved ones are gone', () {
      expect(
        buildInbox(
          InboxRows(
            sos: [sosCall(1, status: 'Resolved')],
            alerts: [alertRow(1, 'sos', status: 'resolved')],
          ),
        ),
        isEmpty,
      );
    });
  });

  group('one thing, one card', () {
    test('the same alert in two lists counts once', () {
      final row = alertRow(1, 'power_cut', severity: 'critical', at: now);
      expect(
        buildInbox(InboxRows(alerts: [row, row]), now: now),
        hasLength(1),
      );
    });

    test('same vehicle, kind and day is one card; another day is another', () {
      final cards = buildInbox(
        InboxRows(
          alerts: [
            alertRow(1, 'speed_exceeded',
                speed: 90, message: 'limit\u00a080', at: now),
            alertRow(2, 'overspeed',
                speed: 96,
                message:
                    'Speed 96\u00a0km/\u2060h, limit\u00a080\u00a0km/\u2060h',
                at: now.subtract(const Duration(hours: 2))),
            alertRow(3, 'speed_exceeded',
                speed: 100, at: now.subtract(const Duration(days: 1))),
          ],
        ),
        now: now,
      );
      expect(cards, hasLength(2));
      expect(cards.first.count, 2);
      expect(cards.first.speed, 96);
      expect(cards.first.limit, 80);
      expect(cards.first.alertIds.toSet(), {1, 2});
    });

    test('a theft alert takes in the power cut that raised it', () {
      final cards = buildInbox(
        InboxRows(
          alerts: [
            alertRow(1, 'power_cut', severity: 'critical', at: now),
            alertRow(2, 'power_cut', severity: 'critical', vehicle: 2, at: now),
          ],
          thefts: [
            TheftAlert(
                id: 9, vehicleId: 1, plate: 'TST-1', title: 'x', time: now),
          ],
        ),
        now: now,
      );
      expect(cards.map((c) => c.kind), [InboxKind.theft, InboxKind.powerCut]);
      expect(cards.last.vehicleId, 2);
    });

    test('online, offline and engine rows never become cards', () {
      final cards = buildInbox(
        InboxRows(
          alerts: [
            for (final (i, t) in [
              'vehicle_offline',
              'device_offline',
              'online',
              'gps_lost',
              'ignition_on',
              'ignition_off',
              'geofence_enter',
            ].indexed)
              alertRow(i, t, at: now),
          ],
        ),
        now: now,
      );
      expect(cards, isEmpty);
    });

    test('an acknowledged speed alert is gone', () {
      expect(
        buildInbox(
          InboxRows(alerts: [
            alertRow(1, 'speed_exceeded', acknowledged: true),
          ]),
        ),
        isEmpty,
      );
    });
  });

  group('no signal', () {
    const old = Duration(hours: 3);

    test('up to two vehicles are separate, more become one card', () {
      List<InboxCard> of(int n) => buildInbox(
            InboxRows(
              fleet: [for (var i = 1; i <= n; i++) car(i, age: old, now: now)],
            ),
            now: now,
          );
      expect(of(2), hasLength(2));
      final many = of(6);
      expect(many, hasLength(1));
      expect(
        InboxWords.of(en, many.single, now: now).title,
        '6 vehicles have no signal',
      );
    });

    test('vehicles without a tracker or never heard are not counted', () {
      expect(
        buildInbox(
          InboxRows(
            fleet: [
              car(1, tracker: false, now: now),
              car(2, everSeen: false, now: now),
              car(3, now: now),
            ],
          ),
          now: now,
        ),
        isEmpty,
      );
    });

    test('an SOS vehicle whose tracker died is counted', () {
      final cards = buildInbox(
        InboxRows(fleet: [car(1, alarm: 'sos', age: old, now: now)]),
        now: now,
      );
      expect(cards.single.kind, InboxKind.noSignal);
    });
  });

  group('service and papers', () {
    test('only missed dates, one card per vehicle', () {
      final cards = buildInbox(
        InboxRows(
          services: [
            service(1, -12),
            service(1, -2),
            service(2, 0),
            service(3, 5),
          ],
        ),
        now: now,
      );
      expect(cards.single.vehicleId, 1);
      final w = InboxWords.of(en, cards.single, now: now);
      expect(w.sub, 'TST-1, 12\u00a0days late');
      expect(w.title, '2 services are late');
    });

    test('a full list uses the total from the server', () {
      final cards = buildInbox(
        InboxRows(
          services: [for (var i = 1; i <= 10; i++) service(i, -1)],
          overdueServices: 34,
        ),
        now: now,
      );
      expect(cards.single.count, 34);
    });

    test('a full list of a few vehicles still says there are others', () {
      final cards = buildInbox(
        InboxRows(
          services: [for (var i = 0; i < 10; i++) service(1 + i % 4, -1)],
          overdueServices: 5,
        ),
        now: now,
      );
      expect(cards.single.count, 10);
    });

    test('due today is not late, whatever the server counts', () {
      final cards = buildInbox(
        InboxRows(
          services: [
            service(1, 0),
            for (var i = 2; i <= 10; i++) service(i, 9)
          ],
          overdueServices: 1,
        ),
        now: now,
      );
      expect(cards, isEmpty);
    });

    test('all papers are one card; the date decides, not the status', () {
      final cards = buildInbox(
        InboxRows(
          papers: [
            paper(1, -1), // still says "Valid"
            paper(2, 10),
            paper(3, 200),
            paper(4, 90, status: 'Expired'), // renewed, old status
          ],
        ),
        now: now,
      );
      final w = InboxWords.of(en, cards.single, now: now);
      expect(w.title, '1 paper is out of date');
      expect(w.sub, '1 paper ends soon');
    });
  });

  test('most urgent first', () {
    final cards = buildInbox(
      InboxRows(
        sos: [sosCall(1, vehicle: 9, at: now)],
        alerts: [
          alertRow(1, 'speed_exceeded', at: now),
          alertRow(2, 'tow', severity: 'medium', at: now),
        ],
        fleet: [car(4, age: const Duration(hours: 2), now: now)],
        services: [service(5, -3)],
        papers: [paper(1, -1)],
      ),
      now: now,
    );
    expect(cards.map((c) => c.kind), [
      InboxKind.sos,
      InboxKind.tow,
      InboxKind.noSignal,
      InboxKind.tooFast,
      InboxKind.service,
      InboxKind.papers,
    ]);
  });

  test('never offers to call somebody else about an alert', () {
    final cards = buildInbox(
      InboxRows(
        alerts: [
          alertRow(1, 'speed_exceeded', driver: 'Old Driver', at: now),
          alertRow(2, 'speed_exceeded',
              vehicle: 2, driver: 'Test Driver', at: now),
        ],
        fleet: [car(1, now: now), car(2, now: now)],
      ),
      now: now,
    );
    expect(cards.firstWhere((c) => c.vehicleId == 1).driverPhone, isNull);
    expect(cards.firstWhere((c) => c.vehicleId == 2).driverPhone, isNotNull);
  });

  test('an alert without a driver is not put on whoever has it now', () {
    final cards = buildInbox(
      InboxRows(
        alerts: [
          alertRow(1, 'speed_exceeded', at: now),
          alertRow(2, 'sos', vehicle: 2, severity: 'critical', at: now),
        ],
        fleet: [car(1, now: now), car(2, now: now)],
      ),
      now: now,
    );
    expect(cards, hasLength(2));
    for (final c in cards) {
      expect(c.driverName, isNull);
      expect(c.driverPhone, isNull);
    }
  });

  test('over the speed limit of the road is "too fast" too', () {
    final cards = buildInbox(
      InboxRows(
        alerts: [
          alertRow(1, 'road_speed_exceeded', speed: 96, at: now),
          alertRow(2, 'speed_exceeded', speed: 90, at: now),
        ],
      ),
      now: now,
    );
    expect(cards.single.kind, InboxKind.tooFast);
    expect(cards.single.events.map((e) => e.id).toSet(), {1, 2});
  });

  test('an unknown tracker alarm is not called SOS', () {
    final cards = buildInbox(
      InboxRows(alerts: [alertRow(1, 'alarm', at: now)]),
      now: now,
    );
    final w = InboxWords.of(en, cards.single, now: now);
    expect('${w.title} ${w.sub}', isNot(contains('SOS')));
    expect(w.sub, contains('Tracker alarm'));
  });

  test('Urdu: a number stays with its own words behind a Latin plate', () {
    final ur = lookupAppLocalizations(const Locale('ur'));
    expect(
      joinParts(ur, ['TST-1', null, '3 X']),
      '\u2068TST-1\u2069\u060C \u20683 X\u2069',
    );
    expect(joinParts(en, ['TST-1', '3 X']), 'TST-1, 3 X');
  });

  test('a normal message ends the alarm of a vehicle', () {
    final before = [car(1, alarm: 'sos')];
    final after = applyLiveUpdate(
      before,
      GpsPosition(
        vehicleId: 1,
        latitude: 31.5,
        longitude: 74.3,
        speed: 0,
        ignition: false,
        timestamp: DateTime.now(),
      ),
    );
    expect(after.single.alarmType, isNull);
    expect(rederiveStatuses(after).single.status, isNot(FleetTrackStatus.sos));
  });

  test('done list: seen notices and resolved SOS, not open ones', () {
    final cards = buildDoneCards(
      sos: [sosCall(1, status: 'Resolved'), sosCall(2)],
      alerts: [
        alertRow(1, 'speed_exceeded',
            acknowledged: true, status: 'acknowledged'),
        alertRow(2, 'sos',
            severity: 'critical',
            vehicle: 3,
            acknowledged: true,
            status: 'acknowledged'),
        alertRow(3, 'power_cut',
            severity: 'critical', vehicle: 4, status: 'resolved'),
      ],
    );
    expect(cards, hasLength(3));
    expect(
        cards.every((c) => c.done == InboxDone.none || c.kind == InboxKind.sos),
        isTrue);
  });

  group('vehicle groups', () {
    final fleet = [
      car(1, speed: 40, ignition: true, now: now),
      car(2, ignition: true, now: now), // engine on, standing
      car(3, now: now),
      car(4, ignition: null, now: now), // engine wire missing
      car(5, age: const Duration(hours: 5), now: now),
      car(6, everSeen: false, now: now),
      car(7, tracker: false, now: now),
      car(8, alarm: 'sos', speed: 30, ignition: true, now: now),
      car(9, alarm: 'sos', now: now),
      car(10, alarm: 'panic', age: const Duration(hours: 1), now: now),
    ];

    test('the three groups always add up to all', () {
      final c = countVehicleGroups(fleet, now: now);
      expect(c.values.fold<int>(0, (a, b) => a + b), fleet.length);
      expect(c[VehicleGroup.moving], 2);
      expect(c[VehicleGroup.parked], 4);
      expect(c[VehicleGroup.noSignal], 4);
    });

    test('words match the group and old speeds are never shown', () {
      String state(FleetVehicleLocation v) =>
          VehicleWords.of(en, v, now: now).state;
      expect(state(fleet[0]), '40\u00a0km/\u2060h');
      expect(state(fleet[1]), 'Engine on, standing');
      expect(state(fleet[2]), 'Parked');
      expect(state(fleet[4]), 'No signal 5\u00a0hours');
      expect(state(fleet[5]), 'Never sent a signal');
      expect(state(fleet[6]), 'No tracker');
      expect(state(fleet[7]), 'Pressed SOS, 30\u00a0km/\u2060h');
      final stale = car(1,
          speed: 60, ignition: true, age: const Duration(minutes: 6), now: now);
      expect(state(stale), 'Moving, 6\u00a0min ago');
    });

    test('old links open the right group', () {
      expect(vehicleGroupFromStatus('idle'), VehicleGroup.parked);
      expect(vehicleGroupFromStatus('moving'), VehicleGroup.moving);
      expect(vehicleGroupFromStatus('offline'), VehicleGroup.noSignal);
      expect(vehicleGroupFromStatus('online'), isNull);
      expect(vehicleGroupFromStatus(null), isNull);
    });
  });

  test('every kind has words in every language', () {
    for (final code in ['en', 'ur', 'ar']) {
      final l10n = lookupAppLocalizations(Locale(code));
      for (final kind in InboxKind.values) {
        final w = InboxWords.of(
          l10n,
          InboxCard(key: 'k', kind: kind, vehicleIds: const {1}, time: now),
          now: now,
        );
        expect(w.title, isNotEmpty, reason: '$code $kind');
        expect(
          w.actionLabel.isEmpty,
          w.action == InboxAction.none,
          reason: '$code $kind',
        );
      }
    }
  });
}
