import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/drivers/data/drivers_api.dart';
import 'package:sheikh_go_driver/features/drivers/domain/driver_models.dart';
import 'package:sheikh_go_driver/features/drivers/presentation/driver_detail_screen.dart';
import 'package:sheikh_go_driver/shared/widgets/owner_ui.dart';

import '../helpers/owner_fakes.dart';
import '../helpers/small_phone.dart';

const _name = 'Muhammad Abdurrahman Siddiqui Test';

class _Drivers extends DriversApi {
  _Drivers({
    this.phone = '0300 1112222',
    this.score = 82,
    this.rankedId = 5,
    this.rankingFails = false,
  }) : super(Dio());

  final String phone;
  final int? score;
  final int rankedId;
  final bool rankingFails;
  int rankings = 0;

  @override
  Future<DriverDetail> getById(int id) async => DriverDetail(
        id: id,
        fullName: _name,
        phone: phone,
        licenseNumber: 'L-1',
        status: 'Available',
        isActive: true,
      );

  @override
  Future<List<DriverRankItem>> ranking() async {
    rankings++;
    if (rankingFails) throw DioException(requestOptions: RequestOptions());
    return [
      DriverRankItem(
        driverId: rankedId,
        driverName: _name,
        // Overall score: must not be called the safety score.
        score: 61,
        rating: 'Fair',
        safetyScore: score,
      ),
    ];
  }

  @override
  Future<List<DriverAssignment>> assignments(
    int id, {
    int page = 1,
    int pageSize = 20,
  }) async =>
      const [];

  @override
  Future<DriverPerformanceSummary> performance(int id) async =>
      throw DioException(requestOptions: RequestOptions());

  @override
  Future<List<DriverViolation>> violations(int id) async => const [];

  @override
  Future<List<DriverAttendanceRow>> attendance(int id) async => const [];

  @override
  Future<List<DriverDocumentItem>> documents(int id) async => const [];
}

const _all = [...ownerPermissions, FleetPermissions.driverViewPerformance];

void main() {
  setUpAll(loadAppFont);

  Future<void> open(
    WidgetTester tester,
    _Drivers api, {
    List<String> roles = const [FleetRole.owner],
    List<String> permissions = _all,
    PhoneCase phone = const PhoneCase('360', Size(360, 640), 1, Locale('en')),
    Brightness brightness = Brightness.light,
  }) =>
      pumpPhone(
        tester,
        const DriverDetailScreen(driverId: 5),
        phone: phone,
        brightness: brightness,
        overrides: <Override>[
          fleetSessionProvider.overrideWithValue(
            ownerSession(roles: roles, permissions: permissions),
          ),
          driversApiProvider.overrideWithValue(api),
        ],
      );

  testWidgets('owner: call button and safety score on top', (tester) async {
    final called = <Object?>[];
    const channel = MethodChannel('plugins.flutter.io/url_launcher');
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(channel, (
      call,
    ) async {
      if (call.method == 'launch') {
        called.add((call.arguments as Map<Object?, Object?>)['url']);
      }
      return true;
    });
    addTearDown(
      () => tester.binding.defaultBinaryMessenger
          .setMockMethodCallHandler(channel, null),
    );
    await open(tester, _Drivers());
    expect(find.text('Safety score: 82'), findsOne);
    expect(
      tester.getTopLeft(find.byType(OwnerButton)).dy,
      lessThan(tester.getTopLeft(find.text(_name)).dy),
    );
    await tester.tap(find.text('Call $_name'));
    await tester.pump();
    expect(called, ['tel:03001112222']);
  });

  testWidgets('no phone, no button', (tester) async {
    await open(tester, _Drivers(phone: ''));
    expect(find.byType(OwnerButton), findsNothing);
    expect(find.text('Safety score: 82'), findsOne);
  });

  testWidgets('no score, no line', (tester) async {
    for (final api in [
      _Drivers(score: null),
      _Drivers(rankedId: 6),
      _Drivers(rankingFails: true),
    ]) {
      await tester.pumpWidget(const SizedBox());
      await open(tester, api);
      expect(api.rankings, 1);
      expect(find.byType(OwnerButton), findsOne);
      expect(find.textContaining('Safety score'), findsNothing);
    }
  });

  testWidgets('the ranking is not asked for without the permission',
      (tester) async {
    for (final permissions in [
      ownerPermissions,
      [
        for (final p in _all)
          if (p != FleetPermissions.gpsView) p,
      ],
    ]) {
      final api = _Drivers();
      await tester.pumpWidget(const SizedBox());
      await open(tester, api, permissions: permissions);
      expect(api.rankings, 0);
      expect(find.textContaining('Safety score'), findsNothing);
      expect(find.byType(OwnerButton), findsOne);
    }
  });

  testWidgets('nothing new for a fleet manager', (tester) async {
    final api = _Drivers();
    await open(tester, api, roles: const [FleetRole.fleetManager]);
    expect(find.text(_name), findsOne);
    expect(find.byType(OwnerButton), findsNothing);
    expect(find.textContaining('Safety score'), findsNothing);
    expect(api.rankings, 0);
  });

  for (final phone in phoneCases) {
    // Only the owner's part: the rest of this page is the older design.
    testWidgets('owner part fits $phone', (tester) async {
      await open(tester, _Drivers(), phone: phone);
      expect(tester.takeException(), isNull);
      final score = find.textContaining(': 82');
      expect(score, findsOne);
      final mine = [
        tester
            .widget<Text>(
              find.descendant(
                of: find.byType(OwnerButton),
                matching: find.byType(Text),
              ),
            )
            .data!,
        tester.widget<Text>(score).data!,
      ];
      expect(
        [
          for (final p in layoutProblems(tester))
            if (mine.any(p.contains)) p,
        ],
        isEmpty,
      );
    });
  }

  testWidgets('owner part in dark mode', (tester) async {
    await open(
      tester,
      _Drivers(),
      phone: phoneCases[1],
      brightness: Brightness.dark,
    );
    expect(find.text('Safety score: 82'), findsOne);
    expect(tester.takeException(), isNull);
  });
}
