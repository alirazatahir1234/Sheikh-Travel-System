import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/offline/connectivity_provider.dart';
import 'package:sheikh_go_driver/core/offline/offline_sync_service.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/gps/presentation/gps_backlog_provider.dart';
import 'package:sheikh_go_driver/features/offline/presentation/offline_queue_screen.dart';

import '../helpers/test_fixtures.dart';

/// Low #10 (rest): the Sync & Connectivity screen shows the GPS backlog,
/// which is queued separately from the offline outbox.
void main() {
  Future<void> pump(WidgetTester tester,
          {required int gps, bool online = true}) =>
      tester.pumpWidget(wrapWithRouter(
        child: const OfflineQueueScreen(),
        overrides: [
          isOnlineProvider.overrideWith((ref) => online),
          offlinePendingCountProvider.overrideWith((ref) => 0),
          offlineQueueProvider.overrideWith((ref) => const []),
          fleetSessionProvider.overrideWithValue(null),
          gpsBacklogCountProvider.overrideWith((ref) => gps),
        ],
      ));

  testWidgets('shows waiting GPS points with Upload now', (tester) async {
    await pump(tester, gps: 12);
    await tester.pump();
    expect(find.text('12 GPS point(s) waiting to upload'), findsOneWidget);
    expect(find.text('Upload now'), findsOneWidget);
  });

  testWidgets('no GPS card when nothing is waiting', (tester) async {
    await pump(tester, gps: 0);
    await tester.pump();
    expect(find.textContaining('GPS point'), findsNothing);
  });
}
