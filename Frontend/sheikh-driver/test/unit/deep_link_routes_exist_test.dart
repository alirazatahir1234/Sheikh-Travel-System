import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/navigation/fleet_nav_config.dart';
import 'package:sheikh_go_driver/features/notifications/services/notification_deep_link.dart';

/// Tapping a notification or a menu tile must never end on "page not found".
/// The full paths are rebuilt from the router source, parents included.
Set<String> _routerPaths() {
  final src = File('lib/core/router/app_router.dart').readAsLinesSync();
  final stack = <(int, String)>[];
  final paths = <String>{};
  final re = RegExp(r"^(\s*)path: '([^']+)'");
  for (final line in src) {
    final m = re.firstMatch(line);
    if (m == null) continue;
    final indent = m.group(1)!.length;
    final path = m.group(2)!;
    while (stack.isNotEmpty && stack.last.$1 >= indent) {
      stack.removeLast();
    }
    final full = path.startsWith('/') ? path : '${stack.last.$2}/$path';
    stack.add((indent, full));
    paths.add(full);
  }
  return paths;
}

bool _known(Set<String> paths, String location) {
  final path = Uri.parse(location).path;
  return paths.any((p) => RegExp(
        '^${p.replaceAll(RegExp(r':\w+'), r'\d+')}\$',
      ).hasMatch(path));
}

void main() {
  final paths = _routerPaths();

  test('every notification type opens a real screen', () {
    const types = [
      'BookingCreated',
      'TripDelayed',
      'VehicleOffline',
      'PaymentReceived',
      'EngineCommandSent',
      'Sos',
      'TripStarted',
      'DriverFatigue',
      'DrivingAnomaly',
      'MaintenanceScheduled',
      'MaintenanceDue',
      'VehicleDocumentExpiring',
      'DriverLicenceExpiring',
      'AccidentRisk',
      'PowerCut',
      'LowBattery',
    ];
    for (final type in types) {
      for (final forDriver in [true, false]) {
        for (final id in [null, 5]) {
          final to = NotificationDeepLink.resolve(
            type: type,
            module: 'Fleet',
            referenceId: id,
            forDriver: forDriver,
          );
          if (to == null) continue;
          expect(_known(paths, to), isTrue,
              reason: '$type (driver: $forDriver, id: $id) opens $to');
        }
      }
    }
  });

  test('every More menu tile opens a real screen', () {
    for (final e in FleetNavConfig.moreEntries) {
      expect(_known(paths, e.route), isTrue, reason: '${e.label}: ${e.route}');
    }
  });
}
