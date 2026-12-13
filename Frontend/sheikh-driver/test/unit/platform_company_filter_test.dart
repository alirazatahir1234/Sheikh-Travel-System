import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive/hive.dart';
import 'package:sheikh_go_driver/core/api/dio_client.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/platform_company_filter.dart';

/// The Super Admin company filter is restored only for an account that may
/// cross tenants, and only from that account's own saved choice.

FleetSession _session({
  required int userId,
  required int tenantId,
  required bool superAdmin,
}) =>
    FleetSession(
      accessToken: 't',
      refreshToken: 'r',
      userId: userId,
      tenantId: tenantId,
      displayName: 'User $userId',
      roles: [superAdmin ? FleetRole.superAdmin : FleetRole.fleetManager],
      permissions: const [FleetPermissions.vehicleView],
      authMode: AuthMode.staff,
    );

Future<void> _settle() async {
  for (var i = 0; i < 10; i++) {
    await Future<void>.delayed(Duration.zero);
  }
}

void main() {
  late StateProvider<FleetSession?> current;
  late ProviderContainer container;
  final prefs = Hive.box<dynamic>('prefs');
  const secure = FlutterSecureStorage();

  Future<void> start(FleetSession? session) async {
    current = StateProvider<FleetSession?>((_) => session);
    container = ProviderContainer(
      overrides: [
        fleetSessionProvider.overrideWith((ref) => ref.watch(current)),
      ],
    );
    container.listen(platformCompanyFilterProvider, (_, __) {});
    await _settle();
  }

  setUp(() async {
    FlutterSecureStorage.setMockInitialValues({});
    AuthHeaderCache.invalidate();
    await prefs.deleteAll(
      prefs.keys
          .where(
              (k) => k is String && k.startsWith(platformCompanyFilterHiveKey))
          .toList(),
    );
  });

  tearDown(() => container.dispose());

  test('normal manager: legacy filter is dropped, no X-Tenant-Id source',
      () async {
    await prefs.put(platformCompanyFilterHiveKey, 7);
    FlutterSecureStorage.setMockInitialValues(
      {platformCompanyFilterStorageKey: '7'},
    );
    await start(_session(userId: 20, tenantId: 2, superAdmin: false));

    expect(container.read(platformCompanyFilterProvider), isNull);
    expect(await secure.read(key: platformCompanyFilterStorageKey), isNull);
  });

  test('super admin: restores only their own saved company', () async {
    await prefs.put(platformCompanyFilterHiveKey, 7); // legacy, shared
    await prefs.put('$platformCompanyFilterHiveKey:1:10', 9);
    await start(_session(userId: 10, tenantId: 1, superAdmin: true));

    expect(container.read(platformCompanyFilterProvider), 9);
    expect(prefs.get(platformCompanyFilterHiveKey), isNull);
    expect(await secure.read(key: platformCompanyFilterStorageKey), '9');
  });

  test('select stores the choice under the signed-in user', () async {
    await start(_session(userId: 10, tenantId: 1, superAdmin: true));
    await container.read(platformCompanyFilterProvider.notifier).select(5);

    expect(prefs.get('$platformCompanyFilterHiveKey:1:10'), 5);
    expect(prefs.get(platformCompanyFilterHiveKey), isNull);
  });

  test('another super admin does not inherit the filter', () async {
    await prefs.put('$platformCompanyFilterHiveKey:1:10', 9);
    await start(_session(userId: 10, tenantId: 1, superAdmin: true));
    expect(container.read(platformCompanyFilterProvider), 9);

    container.read(current.notifier).state =
        _session(userId: 11, tenantId: 1, superAdmin: true);
    await _settle();

    // The secure copy of 9 is still there (sign-out's deleteAll clears it
    // in the real flow), but the new user's own key is empty.
    expect(prefs.get('$platformCompanyFilterHiveKey:1:11'), isNull);
    container.read(current.notifier).state = null;
    await _settle();
    expect(container.read(platformCompanyFilterProvider), isNull);
    expect(await secure.read(key: platformCompanyFilterStorageKey), isNull);
  });

  test('select: listeners see the new company in the X-Tenant-Id source',
      () async {
    // Dashboard / fleet hub refetch the moment the filter changes. That
    // request must already carry the new company, never the previous one
    // under the new company's label.
    AuthHeaderCache.setCrossTenantAllowed(true);
    addTearDown(() => AuthHeaderCache.setCrossTenantAllowed(false));
    await start(_session(userId: 10, tenantId: 1, superAdmin: true));
    await container.read(platformCompanyFilterProvider.notifier).select(3);

    final seen = <Future<int?>>[];
    container.listen<int?>(platformCompanyFilterProvider, (_, next) {
      // What the dio interceptor would send right now.
      seen.add(AuthHeaderCache.companyFilterId(secure));
    });

    await container.read(platformCompanyFilterProvider.notifier).select(5);
    expect(await seen.single, 5);

    await container.read(platformCompanyFilterProvider.notifier).select(null);
    expect(await seen.last, isNull);
  });

  test('signed out: state is null and select is ignored', () async {
    await start(null);
    await container.read(platformCompanyFilterProvider.notifier).select(5);

    expect(container.read(platformCompanyFilterProvider), isNull);
    expect(
        prefs.keys.where(
          (k) => k is String && k.startsWith(platformCompanyFilterHiveKey),
        ),
        isEmpty);
  });
}
