import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../../core/time/tenant_time.dart';
import '../../../core/l10n/l10n.dart';

class GpsMileageDashboardScreen extends ConsumerStatefulWidget {
  const GpsMileageDashboardScreen({super.key});

  @override
  ConsumerState<GpsMileageDashboardScreen> createState() =>
      _GpsMileageDashboardScreenState();
}

class _GpsMileageDashboardScreenState
    extends ConsumerState<GpsMileageDashboardScreen> {
  bool _loading = true;
  String? _error;
  Map<String, dynamic> _data = const {};
  String _range = 'today';

  @override
  void initState() {
    super.initState();
    unawaited(_load());
  }

  (DateTime, DateTime) _window() {
    final now = DateTime.now();
    switch (_range) {
      case 'week':
        return (now.subtract(const Duration(days: 7)), now);
      case 'month':
        return (now.subtract(const Duration(days: 30)), now);
      case 'year':
        return (now.subtract(const Duration(days: 365)), now);
      case 'today':
      default:
        return (TenantTime.dayBoundsUtc(now).$1, now);
    }
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final (from, to) = _window();
      final res = await ref.read(dioProvider).get<Map<String, dynamic>>(
        '/gps/analytics/distance',
        queryParameters: {
          'from': from.toUtc().toIso8601String(),
          'to': to.toUtc().toIso8601String(),
        },
      );
      if (mounted) {
        setState(() => _data = ApiResponseParser.dataMap(res.data));
      }
    } catch (e) {
      if (mounted) setState(() => _error = ErrorHandler.message(e));
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  num? _n(String a, [String? b]) =>
      (_data[a] ?? (b == null ? null : _data[b])) as num?;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Text(context.l10n.mileageDashboard),
        actions: [
          IconButton(
            onPressed: _loading ? null : _load,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: Column(
        children: [
          SizedBox(
            height: 48,
            child: ListView(
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
              children: [
                for (final opt in [
                  ('today', context.l10n.today2),
                  ('week', context.l10n.weekly),
                  ('month', context.l10n.monthly),
                  ('year', context.l10n.yearly),
                ])
                  Padding(
                    padding: const EdgeInsetsDirectional.only(end: 8),
                    child: ChoiceChip(
                      label: Text(opt.$2),
                      selected: _range == opt.$1,
                      onSelected: (_) {
                        setState(() => _range = opt.$1);
                        unawaited(_load());
                      },
                    ),
                  ),
              ],
            ),
          ),
          Expanded(
            child: _loading
                ? const Center(child: SgBrandLoader())
                : _error != null
                    ? SgErrorView(message: _error!, onRetry: _load)
                    : RefreshIndicator(
                        onRefresh: _load,
                        child: ListView(
                          padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                          children: [
                            SgCard(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(
                                    context.l10n.distance,
                                    style: TextStyle(
                                        color: context.sg.textSecondary),
                                  ),
                                  const SizedBox(height: 6),
                                  Text(
                                    context.l10n.km2(
                                        (_n('distanceKm', 'DistanceKm') ??
                                                _n('totalDistanceKm',
                                                    'TotalDistanceKm') ??
                                                0)
                                            .toStringAsFixed(1)),
                                    style: const TextStyle(
                                      fontSize: 28,
                                      fontWeight: FontWeight.w800,
                                    ),
                                  ),
                                  const SizedBox(height: 12),
                                  Text(
                                    context.l10n.avgDailyKm(
                                        (_n('avgDailyKm', 'AvgDailyKm') ?? 0)
                                            .toStringAsFixed(1)),
                                    style: TextStyle(
                                      color: context.sg.textSecondary,
                                    ),
                                  ),
                                  Text(
                                    context.l10n.drivingMin((_n(
                                            'drivingMinutes',
                                            'DrivingMinutes') ??
                                        0)),
                                    style: TextStyle(
                                      color: context.sg.textSecondary,
                                    ),
                                  ),
                                ],
                              ),
                            ),
                            const SizedBox(height: 12),
                            Text(
                              context.l10n.openVehicleHistoryPlaybackForRoute,
                              style: TextStyle(
                                color: context.sg.textSecondary,
                                height: 1.4,
                              ),
                            ),
                          ],
                        ),
                      ),
          ),
        ],
      ),
    );
  }
}
