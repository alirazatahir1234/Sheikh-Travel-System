import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/format/format.dart';
import '../../../core/l10n/l10n.dart';
import '../../../shared/widgets/open_location.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../data/anomalies_api.dart';
import '../domain/fleet_anomaly.dart';

/// Key: true = only events nobody has reviewed yet.
final anomaliesProvider =
    FutureProvider.autoDispose.family<List<FleetAnomaly>, bool>(
  (ref, unreviewedOnly) =>
      ref.watch(anomaliesApiProvider).list(unreviewedOnly: unreviewedOnly),
);

String anomalyTitle(AppLocalizations l10n, String type) => switch (type) {
      'sudden_speed_drop' => l10n.anomalySpeedDrop,
      'off_route' => l10n.anomalyOffRoute,
      'night_unknown_area' => l10n.anomalyNightArea,
      _ => l10n.anomalyOther,
    };

/// Driving anomalies found by the server, for owners and managers.
class AnomaliesScreen extends ConsumerStatefulWidget {
  const AnomaliesScreen({super.key});

  @override
  ConsumerState<AnomaliesScreen> createState() => _AnomaliesScreenState();
}

class _AnomaliesScreenState extends ConsumerState<AnomaliesScreen> {
  bool _unreviewedOnly = true;
  final _busy = <int>{};

  Future<void> _review(FleetAnomaly a) async {
    setState(() => _busy.add(a.id));
    try {
      await ref.read(anomaliesApiProvider).markReviewed(a.id);
      ref.invalidate(anomaliesProvider);
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context)
          .showSnackBar(SnackBar(content: Text(ErrorHandler.message(e))));
    } finally {
      if (mounted) setState(() => _busy.remove(a.id));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final async = ref.watch(anomaliesProvider(_unreviewedOnly));
    final canReview = ref
            .watch(fleetSessionProvider)
            ?.hasPermission(FleetPermissions.vehicleUpdate) ??
        false;
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: Text(l10n.drivingAnomalies)),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
            child: SizedBox(
              width: double.infinity,
              child: SegmentedButton<bool>(
                showSelectedIcon: false,
                segments: [
                  ButtonSegment(
                      value: true, label: Text(l10n.anomaliesToReview)),
                  ButtonSegment(value: false, label: Text(l10n.all)),
                ],
                selected: {_unreviewedOnly},
                onSelectionChanged: (s) =>
                    setState(() => _unreviewedOnly = s.first),
              ),
            ),
          ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: () =>
                  ref.refresh(anomaliesProvider(_unreviewedOnly).future),
              child: async.when(
                skipLoadingOnReload: true,
                loading: () => const Center(child: SgBrandLoader()),
                error: (e, _) => _Scrollable(
                  child: SgErrorView(
                    message: ErrorHandler.message(e),
                    onRetry: () =>
                        ref.invalidate(anomaliesProvider(_unreviewedOnly)),
                  ),
                ),
                data: (items) => items.isEmpty
                    ? _Scrollable(
                        child: SgEmptyState(
                          icon: Icons.verified_outlined,
                          title: l10n.noAnomalies,
                          subtitle: l10n.noAnomaliesHint,
                        ),
                      )
                    : ListView.separated(
                        physics: const AlwaysScrollableScrollPhysics(),
                        padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                        itemCount: items.length,
                        separatorBuilder: (_, __) => const SizedBox(height: 10),
                        itemBuilder: (_, i) => _AnomalyCard(
                          item: items[i],
                          busy: _busy.contains(items[i].id),
                          onReview: canReview && !items[i].isReviewed
                              ? () => _review(items[i])
                              : null,
                        ),
                      ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

/// Keeps pull-to-refresh working on the empty and error states.
class _Scrollable extends StatelessWidget {
  const _Scrollable({required this.child});
  final Widget child;

  @override
  Widget build(BuildContext context) => ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(16, 48, 16, 24),
        children: [child],
      );
}

class _AnomalyCard extends StatelessWidget {
  const _AnomalyCard({required this.item, required this.busy, this.onReview});
  final FleetAnomaly item;
  final bool busy;
  final VoidCallback? onReview;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final p = context.sg;
    final color = switch (item.severity.toLowerCase()) {
      'critical' || 'high' => context.sg.danger,
      _ => AppColors.warning,
    };
    final who = [
      if ((item.vehicleName ?? '').isNotEmpty) item.vehicleName!,
      if ((item.driverName ?? '').isNotEmpty) item.driverName!,
    ].join(' · ');
    return SgCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(Icons.alt_route_outlined, color: color, size: 20),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  anomalyTitle(l10n, item.type),
                  style: const TextStyle(fontWeight: FontWeight.w700),
                ),
              ),
              const SizedBox(width: 8),
              Text(
                formatRelativeTime(item.createdAt, l10n: l10n),
                style: TextStyle(fontSize: 12, color: p.textMuted),
              ),
            ],
          ),
          if (who.isNotEmpty) ...[
            const SizedBox(height: 6),
            Text(who, style: const TextStyle(fontWeight: FontWeight.w600)),
          ],
          if ((item.details ?? '').isNotEmpty) ...[
            const SizedBox(height: 4),
            Text(item.details!, style: TextStyle(color: p.textSecondary)),
          ],
          const SizedBox(height: 8),
          Wrap(
            spacing: 8,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              if (item.latitude != null && item.longitude != null)
                TextButton.icon(
                  onPressed: () =>
                      openLocation(context, item.latitude!, item.longitude!),
                  icon: const Icon(Icons.map_outlined, size: 18),
                  label: Text(l10n.openMap),
                ),
              if (item.isReviewed)
                StatusBadge(l10n.reviewed, color: AppColors.success)
              else if (onReview != null)
                FilledButton.tonal(
                  onPressed: busy ? null : onReview,
                  child: Text(l10n.markReviewed),
                ),
            ],
          ),
        ],
      ),
    );
  }
}
