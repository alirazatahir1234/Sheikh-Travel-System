import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/dio_client.dart';
import '../data/driver_score_api.dart';
import '../domain/driver_score_models.dart';

final driverScoreApiProvider = Provider<DriverScoreApi>((ref) {
  return DriverScoreApi(ref.watch(dioProvider));
});

/// Window must match the ERP's "Driver Score" KPI so a driver sees the same
/// rank the dispatcher sees. ERP uses 7 days; mobile used to default to 30
/// and showed a different number at the same moment.
const driverScoreWindowDays = 7;

final myDriverGpsScoreProvider =
    FutureProvider.autoDispose<DriverGpsScore>((ref) async {
  final to = DateTime.now().toUtc();
  final from = to.subtract(const Duration(days: driverScoreWindowDays));
  return ref.watch(driverScoreApiProvider).myScore(from: from, to: to);
});
