import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../domain/driver_score_models.dart';
import 'driver_score_notifier.dart';
import '../../../core/l10n/l10n.dart';
import 'widgets/score_widgets.dart';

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
        data: (s) => ListView(
          padding: AppSpacing.screen,
          children: [
            _ScoreHero(score: s),
            const SizedBox(height: AppSpacing.lg),
            ScoreMetricBar(
              icon: Icons.shield_outlined,
              label: context.l10n.safety,
              value: s.safetyScore,
            ),
            ScoreMetricBar(
              icon: Icons.local_gas_station_outlined,
              label: context.l10n.fuelEfficiency,
              value: s.fuelEfficiencyScore,
            ),
            ScoreMetricBar(
              icon: Icons.schedule_rounded,
              label: context.l10n.onTimeDelivery,
              value: s.onTimeScore,
            ),
            _MetricRow(label: context.l10n.tripsInPeriod, value: '${s.tripCount}'),
            if (s.rewardEligible)
              _NoteCard(
                color: AppColors.success,
                text:
                    context.l10n.topPerformerYouQualifyForFleet,
              ),
            if (s.needsTraining)
              _NoteCard(
                color: AppColors.warning,
                text:
                    context.l10n.coachingRecommendedReviewSafetyAndOn,
              ),
            if (s.isPartial)
              _NoteCard(
                color: AppColors.info,
                text:
                    context.l10n.someTelematicsInputsWereUnavailableScore,
              ),
          ],
        ),
      ),
    );
  }
}

class _ScoreHero extends StatelessWidget {
  const _ScoreHero({required this.score});
  final DriverGpsScore score;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: BoxDecoration(
        borderRadius: BorderRadius.circular(AppRadii.lg),
        gradient: const LinearGradient(
          begin: Alignment.topLeft,
          end: Alignment.bottomRight,
          colors: [AppColors.splashNavyTop, AppColors.splashNavyBottom],
        ),
      ),
      child: Row(
        children: [
          ScoreRing(
            progress: score.score / 100,
            label: '${score.score}',
            sublabel: '/ 100',
          ),
          const SizedBox(width: AppSpacing.lg),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  context.l10n.overallScore.toUpperCase(),
                  style: TextStyle(
                    color: Colors.white.withValues(alpha: 0.7),
                    fontSize: 11,
                    letterSpacing: 1.2,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  score.rating,
                  style: const TextStyle(
                    color: Colors.white,
                    fontSize: 20,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                const SizedBox(height: 10),
                Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
                  decoration: BoxDecoration(
                    color: Colors.white.withValues(alpha: 0.12),
                    borderRadius: BorderRadius.circular(AppRadii.pill),
                  ),
                  child: Text(
                    score.rank > 0
                        ? '${context.l10n.fleetRank} ${context.l10n.ofLabel(score.rank, score.totalDrivers)}'
                        : '${context.l10n.fleetRank} —',
                    style: const TextStyle(
                      color: Colors.white,
                      fontSize: 12,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
              ],
            ),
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
