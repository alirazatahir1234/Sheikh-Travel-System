import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_fit_text.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../../core/time/tenant_time.dart';
import '../../../core/l10n/l10n.dart';

class GpsFuelDashboardScreen extends ConsumerStatefulWidget {
  const GpsFuelDashboardScreen({super.key});

  @override
  ConsumerState<GpsFuelDashboardScreen> createState() =>
      _GpsFuelDashboardScreenState();
}

class _GpsFuelDashboardScreenState
    extends ConsumerState<GpsFuelDashboardScreen> {
  bool _loading = true;
  String? _error;
  Map<String, dynamic> _data = const {};

  @override
  void initState() {
    super.initState();
    unawaited(_load());
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final now = DateTime.now();
      final from = TenantTime.dayBoundsUtc(now).$1;
      final res = await ref.read(dioProvider).get<Map<String, dynamic>>(
        ApiEndpoints.gpsFuelAnalytics,
        queryParameters: {
          'from': from.toUtc().toIso8601String(),
          'to': now.toUtc().toIso8601String(),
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
    final currency = NumberFormat.compactCurrency(symbol: '');
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Text(context.l10n.fuelDashboard),
        actions: [
          IconButton(
            onPressed: _loading ? null : _load,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: _loading
          ? const Center(child: SgBrandLoader())
          : _error != null
              ? SgErrorView(message: _error!, onRetry: _load)
              : RefreshIndicator(
                  onRefresh: _load,
                  child: ListView(
                    padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                    children: [
                      SgSectionTitle(context.l10n.today2),
                      const SizedBox(height: 8),
                      SgEqualHeightGrid(
                        columns: 2,
                        spacing: 10,
                        children: [
                          _kpi(
                            context.l10n.consumed,
                            '${(_n('consumedLiters', 'ConsumedLiters') ?? _n('todayLiters', 'TodayLiters') ?? 0).toStringAsFixed(1)} L',
                          ),
                          _kpi(
                            context.l10n.cost,
                            currency.format(
                              (_n('todayCost', 'TodayCost') ??
                                      _n('cost', context.l10n.cost) ??
                                      0)
                                  .toDouble(),
                            ),
                          ),
                          _kpi(
                            context.l10n.refills,
                            '${_n('refillCount', 'RefillCount') ?? _n('refills', context.l10n.refills) ?? 0}',
                          ),
                          _kpi(
                            context.l10n.efficiency2,
                            '${(_n('avgEfficiency', 'AvgEfficiency') ?? _n('efficiency', context.l10n.efficiency2) ?? 0).toStringAsFixed(1)} km/L',
                          ),
                        ],
                      ),
                      const SizedBox(height: 20),
                      Text(
                        context.l10n.openVehicleFuelTabForPer,
                        style: TextStyle(
                          color: context.sg.textSecondary,
                          height: 1.4,
                        ),
                      ),
                    ],
                  ),
                ),
    );
  }

  Widget _kpi(String label, String value) {
    return SgCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(label,
              style: TextStyle(fontSize: 12, color: context.sg.textSecondary)),
          const SizedBox(height: 6),
          SgFitText(
            child: Text(value,
                style:
                    const TextStyle(fontSize: 18, fontWeight: FontWeight.w800)),
          ),
        ],
      ),
    );
  }
}
