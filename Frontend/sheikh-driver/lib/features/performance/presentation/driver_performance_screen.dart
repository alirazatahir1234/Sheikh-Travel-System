import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_ui.dart';
import 'driver_score_notifier.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/l10n/ui_text.dart';

class DriverPerformanceScreen extends ConsumerWidget {
  const DriverPerformanceScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(myDriverGpsScoreProvider);
    return Scaffold(
      appBar: AppBar(title: Text(context.l10n.myPerformance2)),
      body: async.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (e, _) => SgErrorView(
          message: formatDioError(e),
          onRetry: () => ref.invalidate(myDriverGpsScoreProvider),
        ),
        data: (s) => RefreshIndicator(
          onRefresh: () async => ref.invalidate(myDriverGpsScoreProvider),
          child: ListView(
            padding: AppSpacing.screen,
            physics: const AlwaysScrollableScrollPhysics(),
            children: [
              // No scored trips yet → don't show a bare "0" that looks like a
              // bad score. The backend returns tripCount=0 before any scored
              // period; show an empty state instead.
              if (s.tripCount == 0)
                const _NoScoreCard()
              else ...[
                _ScoreHero(score: s),
                const SizedBox(height: AppSpacing.sm),
                // Make the ranking window plain — a driver otherwise can't tell
                // whether a "Rank 7 of 40" is today, this week, or this month.
                Text(
                  context.l10n.last7Days,
                  style: TextStyle(
                    fontSize: 12,
                    color: context.sg.ink(AppColors.textMuted),
                    fontWeight: FontWeight.w600,
                  ),
                ),
                const SizedBox(height: AppSpacing.md),
                _MetricRow(
                    label: context.l10n.fleetRank,
                    value: s.rank > 0
                        ? context.l10n.ofLabel(s.rank, s.totalDrivers)
                        : '—'),
                _MetricRow(label: context.l10n.safety, value: '${s.safetyScore}'),
                _MetricRow(
                    label: context.l10n.fuelEfficiency,
                    value: '${s.fuelEfficiencyScore}'),
                _MetricRow(
                    label: context.l10n.onTimeDelivery, value: '${s.onTimeScore}'),
                _MetricRow(
                    label: context.l10n.tripsInPeriod, value: '${s.tripCount}'),
                if (s.rewardEligible)
                  _NoteCard(
                    color: AppColors.success,
                    text: context.l10n.topPerformerYouQualifyForFleet,
                  ),
                if (s.needsTraining)
                  _NoteCard(
                    color: AppColors.warning,
                    text: context.l10n.coachingRecommendedReviewSafetyAndOn,
                  ),
                if (s.isPartial)
                  _NoteCard(
                    color: context.sg.info,
                    text: context.l10n.someTelematicsInputsWereUnavailableScore,
                  ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

class _NoScoreCard extends StatelessWidget {
  const _NoScoreCard();
  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: BoxDecoration(
        borderRadius: BorderRadius.circular(AppRadii.lg),
        color: context.sg.brand.withValues(alpha: 0.06),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(Icons.insights_outlined, color: context.sg.brand),
          const SizedBox(height: AppSpacing.sm),
          Text(context.l10n.overallScore,
              style: Theme.of(context).textTheme.labelLarge),
          const SizedBox(height: 4),
          Text('—',
              style: Theme.of(context).textTheme.displaySmall?.copyWith(
                    fontWeight: FontWeight.w800,
                    color: context.sg.brand,
                  )),
          Text(context.l10n.someTelematicsInputsWereUnavailableScore,
              style: Theme.of(context).textTheme.bodyMedium),
        ],
      ),
    );
  }
}

class _ScoreHero extends StatelessWidget {
  const _ScoreHero({required this.score});
  final dynamic score;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: BoxDecoration(
        borderRadius: BorderRadius.circular(AppRadii.lg),
        gradient: LinearGradient(
          colors: [
            context.sg.brand.withValues(alpha: 0.12),
            AppColors.accent.withValues(alpha: 0.08),
          ],
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(context.l10n.overallScore,
              style: Theme.of(context).textTheme.labelLarge),
          Text(
            '${score.score}',
            style: Theme.of(context).textTheme.displaySmall?.copyWith(
                  fontWeight: FontWeight.w800,
                  color: context.sg.brand,
                ),
          ),
          Text(
            trUi(context.l10n, '${score.rating}'),
            style: Theme.of(context).textTheme.titleMedium,
          ),
        ],
      ),
    );
  }
}

class _NoteCard extends StatelessWidget {
  const _NoteCard({required this.color, required this.text});
  final Color color;
  final String text;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(top: AppSpacing.sm),
      child: Container(
        width: double.infinity,
        padding: const EdgeInsets.all(AppSpacing.md),
        decoration: BoxDecoration(
          borderRadius: BorderRadius.circular(AppRadii.md),
          border: Border.all(color: color.withValues(alpha: 0.45)),
          color: color.withValues(alpha: 0.08),
        ),
        child: Text(text),
      ),
    );
  }
}

class _MetricRow extends StatelessWidget {
  const _MetricRow({required this.label, required this.value});
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 8),
      child: Row(
        children: [
          Expanded(
              child: Text(label,
                  style: const TextStyle(fontWeight: FontWeight.w600))),
          Text(value),
        ],
      ),
    );
  }
}
