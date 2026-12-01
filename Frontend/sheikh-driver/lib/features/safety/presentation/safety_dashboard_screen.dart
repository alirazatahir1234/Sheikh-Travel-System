import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../attendance/domain/attendance_model.dart';
import '../../attendance/presentation/attendance_notifier.dart';
import '../../fatigue/data/fatigue_api.dart';
import '../../fatigue/presentation/fatigue_response_screen.dart';
import '../../performance/presentation/driver_score_notifier.dart';
import '../../performance/presentation/widgets/score_widgets.dart';

/// Hours on shift after which the driver is asked to take a break.
/// Mirrors the dispatch policy the ERP enforces for duty rosters.
const double kShiftWatchHours = 6;
const double kShiftRestHours = 9;
const double kShiftBarCapHours = 12;

/// Outstanding fatigue check the backend is waiting on an acknowledgement for.
final fatigueActivePromptProvider =
    FutureProvider.autoDispose<FatigueActivePrompt?>((ref) async {
  return ref.read(fatigueApiProvider).fetchActivePrompt();
});

/// Hours elapsed on today's shift. Null when the driver has not checked in.
/// An open shift (no check-out yet) counts up to now.
final shiftHoursTodayProvider = Provider.autoDispose<double?>((ref) {
  final records = ref.watch(attendanceHistoryProvider).valueOrNull;
  if (records == null) return null;
  final today = DateTime.now();
  final day = groupAttendanceByDay(records).where((d) {
    return d.date.year == today.year &&
        d.date.month == today.month &&
        d.date.day == today.day;
  }).firstOrNull;
  final start = day?.checkIn?.recordedAt;
  if (start == null) return null;
  final end = day?.checkOut?.recordedAt ?? DateTime.now();
  final minutes = end.difference(start).inMinutes;
  if (minutes <= 0) return 0;
  return minutes / 60.0;
});

class SafetyDashboardScreen extends ConsumerWidget {
  const SafetyDashboardScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final scoreAsync = ref.watch(myDriverGpsScoreProvider);
    final prompt = ref.watch(fatigueActivePromptProvider).valueOrNull;
    final shiftHours = ref.watch(shiftHoursTodayProvider);

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: const Text('Safety & Fatigue')),
      body: RefreshIndicator(
        color: AppColors.primary,
        onRefresh: () async {
          ref.invalidate(myDriverGpsScoreProvider);
          ref.invalidate(fatigueActivePromptProvider);
          ref.invalidate(attendanceHistoryProvider);
        },
        child: ListView(
          padding: AppSpacing.screen,
          children: [
            if (prompt != null) ...[
              _ActivePromptCard(prompt: prompt),
              const SizedBox(height: AppSpacing.md),
            ],
            scoreAsync.when(
              loading: () => const SgSkeleton(height: 148),
              error: (e, _) => SgErrorView(
                message: formatDioError(e),
                onRetry: () => ref.invalidate(myDriverGpsScoreProvider),
              ),
              data: (s) => _SafetyIndexHero(
                safetyScore: s.safetyScore,
                overallScore: s.score,
                rating: s.rating,
                isPartial: s.isPartial,
              ),
            ),
            const SizedBox(height: AppSpacing.lg),
            const SgSectionTitle('Driving telemetry'),
            const SizedBox(height: AppSpacing.sm),
            scoreAsync.when(
              loading: () => const SgSkeleton(height: 88),
              error: (_, __) => const SizedBox.shrink(),
              data: (s) => Column(
                children: [
                  ScoreMetricBar(
                    icon: Icons.shield_outlined,
                    label: 'Safety',
                    value: s.safetyScore,
                    caption: 'Harsh braking, cornering and speeding events.',
                  ),
                  ScoreMetricBar(
                    icon: Icons.local_gas_station_outlined,
                    label: 'Fuel efficiency',
                    value: s.fuelEfficiencyScore,
                    caption: 'Idling and acceleration against fleet average.',
                  ),
                  ScoreMetricBar(
                    icon: Icons.schedule_rounded,
                    label: 'On-time delivery',
                    value: s.onTimeScore,
                    caption: 'Pickups and drop-offs inside the booked window.',
                  ),
                ],
              ),
            ),
            const SizedBox(height: AppSpacing.sm),
            const SgSectionTitle('Shift fatigue'),
            const SizedBox(height: AppSpacing.sm),
            _ShiftFatigueCard(hours: shiftHours),
            const SizedBox(height: AppSpacing.md),
            const _FatigueMonitorCard(),
            const SizedBox(height: AppSpacing.lg),
          ],
        ),
      ),
    );
  }
}

class _SafetyIndexHero extends StatelessWidget {
  const _SafetyIndexHero({
    required this.safetyScore,
    required this.overallScore,
    required this.rating,
    required this.isPartial,
  });

  final int safetyScore;
  final int overallScore;
  final String rating;
  final bool isPartial;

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
            progress: safetyScore / 100,
            label: '$safetyScore',
            sublabel: 'OF 100',
          ),
          const SizedBox(width: AppSpacing.lg),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'EXECUTIVE SAFETY INDEX',
                  style: TextStyle(
                    color: Colors.white.withValues(alpha: 0.7),
                    fontSize: 11,
                    letterSpacing: 1.1,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  rating,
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
                    'Overall performance $overallScore',
                    style: const TextStyle(
                      color: Colors.white,
                      fontSize: 12,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
                if (isPartial) ...[
                  const SizedBox(height: 8),
                  Text(
                    'Partial telematics data for this period.',
                    style: TextStyle(
                      color: Colors.white.withValues(alpha: 0.75),
                      fontSize: 11,
                    ),
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _ShiftFatigueCard extends StatelessWidget {
  const _ShiftFatigueCard({required this.hours});

  /// Null when there is no check-in for today.
  final double? hours;

  @override
  Widget build(BuildContext context) {
    final h = hours;
    if (h == null) {
      return SgCard(
        padding: const EdgeInsets.all(16),
        child: Row(
          children: [
            Icon(Icons.bedtime_outlined, color: context.sg.textSecondary),
            const SizedBox(width: 12),
            Expanded(
              child: Text(
                'Not on shift. Clock in from Attendance to track duty hours.',
                style: TextStyle(color: context.sg.textSecondary, fontSize: 13),
              ),
            ),
          ],
        ),
      );
    }

    final (color, status, advice) = h >= kShiftRestHours
        ? (
            AppColors.error,
            'Rest advised',
            'You have been on duty over ${kShiftRestHours.toInt()} hours. Tell dispatch before taking another trip.'
          )
        : h >= kShiftWatchHours
            ? (
                AppColors.warning,
                'Monitor',
                'Past ${kShiftWatchHours.toInt()} hours on duty. Plan a break between trips.'
              )
            : (
                AppColors.success,
                'Fresh',
                'Duty hours are within the normal shift window.'
              );

    final whole = h.floor();
    final mins = ((h - whole) * 60).round();

    return SgCard(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  'Hours on shift today',
                  style: TextStyle(
                    color: context.sg.textSecondary,
                    fontSize: 13,
                    fontWeight: FontWeight.w600,
                  ),
                ),
              ),
              StatusBadge(status, color: color),
            ],
          ),
          const SizedBox(height: 8),
          Text(
            '${whole}h ${mins.toString().padLeft(2, '0')}m',
            style: TextStyle(
              color: context.sg.textPrimary,
              fontSize: 26,
              fontWeight: FontWeight.w800,
            ),
          ),
          const SizedBox(height: 12),
          ClipRRect(
            borderRadius: BorderRadius.circular(AppRadii.pill),
            child: LinearProgressIndicator(
              value: (h / kShiftBarCapHours).clamp(0.0, 1.0),
              minHeight: 8,
              backgroundColor: color.withValues(alpha: 0.15),
              valueColor: AlwaysStoppedAnimation(color),
            ),
          ),
          const SizedBox(height: 10),
          Text(
            advice,
            style: TextStyle(color: context.sg.textMuted, fontSize: 12),
          ),
        ],
      ),
    );
  }
}

class _FatigueMonitorCard extends StatelessWidget {
  const _FatigueMonitorCard();

  @override
  Widget build(BuildContext context) {
    return SgCard(
      onTap: () => context.push('/fatigue/monitor'),
      padding: const EdgeInsets.all(16),
      child: Row(
        children: [
          const SgIconWell(
            icon: Icons.visibility_outlined,
            color: AppColors.primary,
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Camera fatigue monitor',
                  style: TextStyle(
                    color: context.sg.textPrimary,
                    fontWeight: FontWeight.w700,
                    fontSize: 14,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  'Prototype. Watches eye closure while parked or on a trip and '
                  'raises a check with dispatch.',
                  style: TextStyle(
                    color: context.sg.textSecondary,
                    fontSize: 12,
                  ),
                ),
              ],
            ),
          ),
          Icon(Icons.chevron_right, color: context.sg.textMuted),
        ],
      ),
    );
  }
}

class _ActivePromptCard extends StatelessWidget {
  const _ActivePromptCard({required this.prompt});
  final FatigueActivePrompt prompt;

  @override
  Widget build(BuildContext context) {
    return SgCard(
      onTap: () => context.push('/fatigue/response'),
      padding: const EdgeInsets.all(16),
      child: Row(
        children: [
          const Icon(Icons.warning_amber_rounded,
              color: AppColors.warning, size: 28),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  prompt.promptTitle,
                  style: TextStyle(
                    color: context.sg.textPrimary,
                    fontWeight: FontWeight.w700,
                    fontSize: 14,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  'Dispatch is waiting for your acknowledgement. Tap to respond.',
                  style: TextStyle(
                    color: context.sg.textSecondary,
                    fontSize: 12,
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
