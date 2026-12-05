import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/maintenance/data/maintenance_api.dart';
import 'package:sheikh_go_driver/features/maintenance/domain/maintenance_models.dart';
import 'package:sheikh_go_driver/features/maintenance/presentation/maintenance_notifier.dart';

MaintenanceRequestItem _req(int id) =>
    MaintenanceRequestItem.fromJson({'id': id, 'requestNumber': 'MR-$id'});

PagedList<MaintenanceRequestItem> _page(List<int> ids) => PagedList(
      items: ids.map(_req).toList(),
      totalCount: ids.length,
      page: 1,
      pageSize: 20,
    );

class _FakeApi implements MaintenanceApi {
  final calls = <String>[];

  /// Replies for listRequests, by status filter.
  final pending = <String?, Completer<PagedList<MaintenanceRequestItem>>>{};

  @override
  Future<MaintenanceDashboard> getDashboard() async {
    calls.add('dashboard');
    return MaintenanceDashboard.empty;
  }

  @override
  Future<MaintenanceRequestStats> requestStats() async {
    calls.add('requestStats');
    return MaintenanceRequestStats.empty;
  }

  @override
  Future<WorkOrderStats> workOrderStats() async {
    calls.add('workOrderStats');
    return WorkOrderStats.empty;
  }

  @override
  Future<PagedList<MaintenanceRequestItem>> listRequests({
    String? status,
    String? search,
    int page = 1,
    int pageSize = 20,
  }) {
    calls.add('requests:$status');
    final c = pending[status];
    return c != null ? c.future : Future.value(_page([1, 2, 3]));
  }

  @override
  Future<PagedList<WorkOrderItem>> listWorkOrders({
    String? status,
    String? search,
    int page = 1,
    int pageSize = 20,
  }) async {
    calls.add('workOrders:$status');
    return const PagedList(items: [], totalCount: 0, page: 1, pageSize: 20);
  }

  @override
  Future<List<MaintenanceScheduleItem>> listSchedules({
    String? status,
    String? search,
    int? vehicleId,
  }) async {
    calls.add('schedules:$status');
    return const [];
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

/// Low #18: a filter chip re-fetched all six endpoints, and the slower of two
/// quick taps could win.
void main() {
  late _FakeApi api;
  late ProviderContainer c;

  setUp(() async {
    api = _FakeApi();
    c = ProviderContainer(overrides: [
      maintenanceApiProvider.overrideWithValue(api),
      sessionScopeKeyProvider.overrideWithValue('3:7'),
    ]);
    c.listen(maintenanceHubProvider, (_, __) {});
    await c.read(maintenanceHubProvider.future);
    api.calls.clear();
  });

  tearDown(() => c.dispose());

  test('a request filter chip reloads only the request list', () async {
    await c
        .read(maintenanceHubProvider.notifier)
        .setRequestStatusFilter('Pending');
    expect(api.calls, ['requests:Pending']);
    final s = c.read(maintenanceHubProvider).requireValue;
    expect(s.requestStatusFilter, 'Pending');
    expect(s.requests.map((r) => r.id), [1, 2, 3]);
  });

  test('the slower reply of an older tap is dropped', () async {
    final slow = Completer<PagedList<MaintenanceRequestItem>>();
    final fast = Completer<PagedList<MaintenanceRequestItem>>();
    api.pending['Pending'] = slow;
    api.pending['Approved'] = fast;
    final hub = c.read(maintenanceHubProvider.notifier);

    final first = hub.setRequestStatusFilter('Pending');
    final second = hub.setRequestStatusFilter('Approved');
    fast.complete(_page([20]));
    await second;
    slow.complete(_page([10]));
    await first;

    final s = c.read(maintenanceHubProvider).requireValue;
    expect(s.requestStatusFilter, 'Approved');
    expect(s.requests.map((r) => r.id), [20]);
    expect(c.read(maintenanceHubProvider).isLoading, isFalse);
  });

  test('pull-to-refresh still reloads everything', () async {
    await c.read(maintenanceHubProvider.notifier).refresh();
    expect(api.calls, containsAll(['dashboard', 'requestStats']));
  });
}
