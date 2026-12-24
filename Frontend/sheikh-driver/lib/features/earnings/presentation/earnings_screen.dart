import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_fit_text.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../settlements/presentation/settlements_screen.dart';
import '../data/earnings_api.dart';
import '../domain/earnings_models.dart';
import '../domain/owner_earnings_models.dart';
import '../../../core/l10n/l10n.dart';

final earningsProvider = FutureProvider.autoDispose<EarningsSummary>(
  (ref) => ref.read(earningsApiProvider).getEarnings(),
);

final ownerEarningsProvider = FutureProvider.autoDispose<OwnerEarningsSummary>(
  (ref) => ref.read(earningsApiProvider).getOwnerEarnings(),
);

class EarningsScreen extends ConsumerWidget {
  const EarningsScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final session = ref.watch(fleetSessionProvider);
    final ownerMode = session != null &&
        !session.isDriverSession &&
        session.canSeeOwnerEarnings;

    if (ownerMode) {
      return const _OwnerEarningsBody();
    }
    return const _DriverEarningsBody();
  }
}

class _OwnerEarningsBody extends ConsumerWidget {
  const _OwnerEarningsBody();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(ownerEarningsProvider);
    final fmt = NumberFormat('#,##0');
    final p = context.sg;

    return Scaffold(
      backgroundColor: p.surface,
      appBar: AppBar(
        title: Text(context.l10n.ownerEarnings),
        actions: [
          IconButton(
            icon: const Icon(Icons.refresh_rounded),
            onPressed: () => ref.invalidate(ownerEarningsProvider),
          ),
        ],
      ),
      body: async.when(
        loading: () => ListView(
          padding: const EdgeInsets.all(16),
          children: const [
            SgSkeleton(height: 120),
            SizedBox(height: 12),
            SgSkeleton(height: 88),
            SizedBox(height: 12),
            SgSkeleton(height: 100),
          ],
        ),
        error: (e, _) => SgErrorView(
          message: e.toString(),
          onRetry: () => ref.invalidate(ownerEarningsProvider),
        ),
        data: (summary) => RefreshIndicator(
          color: AppColors.primary,
          onRefresh: () async => ref.invalidate(ownerEarningsProvider),
          child: ListView(
            padding: const EdgeInsets.all(16),
            children: [
              _OwnerShareHero(summary: summary, fmt: fmt),
              const SizedBox(height: 16),
              _OwnerSplitRow(summary: summary, fmt: fmt),
              const SizedBox(height: 16),
              _OwnerPeriodGrid(summary: summary, fmt: fmt),
              const SizedBox(height: 16),
              const _SettlementsTeaser(ownerMode: true),
              const SizedBox(height: 16),
              _OwnerBreakdownCard(summary: summary, fmt: fmt),
              const SizedBox(height: 24),
            ],
          ),
        ),
      ),
    );
  }
}

class _OwnerShareHero extends StatelessWidget {
  const _OwnerShareHero({required this.summary, required this.fmt});
  final OwnerEarningsSummary summary;
  final NumberFormat fmt;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Card(
      color: AppColors.primary.withValues(alpha: 0.08),
      child: Padding(
        padding: const EdgeInsets.all(20),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              context.l10n.yourRemainingShare,
              style: TextStyle(
                fontSize: 13,
                color: p.textSecondary,
                fontWeight: FontWeight.w600,
              ),
            ),
            const SizedBox(height: 6),
            Text(
              'PKR ${fmt.format(summary.ownerRemaining)}',
              style: const TextStyle(
                fontSize: 28,
                fontWeight: FontWeight.w800,
                color: AppColors.primary,
              ),
            ),
            const SizedBox(height: 8),
            Text(
              context.l10n.tripGrossPkrDriverSharePkr(
                  fmt.format(summary.grossTripRevenue),
                  fmt.format(summary.driverShare)),
              style: TextStyle(
                fontSize: 12,
                color: p.textSecondary,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _OwnerSplitRow extends StatelessWidget {
  const _OwnerSplitRow({required this.summary, required this.fmt});
  final OwnerEarningsSummary summary;
  final NumberFormat fmt;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          child: _StatusAmountCard(
            label: context.l10n.tripGross,
            amount: summary.grossTripRevenue,
            icon: Icons.receipt_long_outlined,
            color: AppColors.accent,
            fmt: fmt,
          ),
        ),
        const SizedBox(width: 12),
        Expanded(
          child: _StatusAmountCard(
            label: context.l10n.driverShare,
            amount: summary.driverShare,
            icon: Icons.person_outline,
            color: AppColors.warning,
            fmt: fmt,
          ),
        ),
      ],
    );
  }
}

class _OwnerPeriodGrid extends StatelessWidget {
  const _OwnerPeriodGrid({required this.summary, required this.fmt});
  final OwnerEarningsSummary summary;
  final NumberFormat fmt;

  @override
  Widget build(BuildContext context) {
    return SgEqualHeightGrid(
      columns: 3,
      spacing: 10,
      children: [
        _MoneyTile(
          label: context.l10n.today2,
          amount: summary.todayOwnerRemaining,
          color: AppColors.primary,
          fmt: fmt,
        ),
        _MoneyTile(
          label: context.l10n.thisWeek,
          amount: summary.thisWeekOwnerRemaining,
          color: AppColors.accent,
          fmt: fmt,
        ),
        _MoneyTile(
          label: context.l10n.thisMonth,
          amount: summary.thisMonthOwnerRemaining,
          color: AppColors.primaryLight,
          fmt: fmt,
        ),
      ],
    );
  }
}

class _OwnerBreakdownCard extends StatelessWidget {
  const _OwnerBreakdownCard({required this.summary, required this.fmt});
  final OwnerEarningsSummary summary;
  final NumberFormat fmt;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Card(
      color: p.card,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              context.l10n.breakdown,
              style: TextStyle(
                fontWeight: FontWeight.w700,
                fontSize: 15,
                color: p.textPrimary,
              ),
            ),
            const SizedBox(height: 12),
            _BreakdownRow(
              icon: Icons.route,
              label: context.l10n.completedTrips,
              value: '${summary.completedTripCount}',
            ),
            _BreakdownRow(
              icon: Icons.local_gas_station,
              label: context.l10n.fuelCost,
              value: 'PKR ${fmt.format(summary.fuelCost)}',
            ),
            _BreakdownRow(
              icon: Icons.account_balance_wallet_outlined,
              label: context.l10n.settlementsInRange,
              value: '${summary.settlementCount}',
            ),
            _BreakdownRow(
              icon: Icons.info_outline,
              label: context.l10n.driverShareSource,
              value: summary.driverShareSource,
              isLast: !summary.dailyDriverShareIsEstimate,
            ),
            if (summary.dailyDriverShareIsEstimate)
              _BreakdownRow(
                icon: Icons.timeline_outlined,
                label: context.l10n.dailySplit,
                value: context.l10n.estimatedSettlementsAllocatedByTripGross,
                isLast: true,
              ),
          ],
        ),
      ),
    );
  }
}

class _DriverEarningsBody extends ConsumerWidget {
  const _DriverEarningsBody();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(earningsProvider);
    final fmt = NumberFormat('#,##0');
    final p = context.sg;

    return Scaffold(
      backgroundColor: p.surface,
      appBar: AppBar(
        title: Text(context.l10n.earnings),
        actions: [
          IconButton(
            icon: const Icon(Icons.refresh_rounded),
            onPressed: () => ref.invalidate(earningsProvider),
          ),
        ],
      ),
      body: async.when(
        loading: () => ListView(
          padding: const EdgeInsets.all(16),
          children: const [
            SgSkeleton(height: 100),
            SizedBox(height: 12),
            SgSkeleton(height: 88),
            SizedBox(height: 12),
            SgSkeleton(height: 160),
          ],
        ),
        error: (e, _) => SgErrorView(
          message: e.toString(),
          onRetry: () => ref.invalidate(earningsProvider),
        ),
        data: (summary) => RefreshIndicator(
          color: AppColors.primary,
          onRefresh: () async => ref.invalidate(earningsProvider),
          child: ListView(
            padding: const EdgeInsets.all(16),
            children: [
              _PeriodGrid(summary: summary, fmt: fmt),
              const SizedBox(height: 16),
              _PaidPendingRow(summary: summary, fmt: fmt),
              const SizedBox(height: 16),
              _VipBonusCard(summary: summary),
              const SizedBox(height: 16),
              const _SettlementsTeaser(ownerMode: false),
              const SizedBox(height: 16),
              _ChartCard(summary: summary, fmt: fmt),
              const SizedBox(height: 16),
              _BreakdownCard(summary: summary, fmt: fmt),
              const SizedBox(height: 24),
            ],
          ),
        ),
      ),
    );
  }
}

class _SettlementsTeaser extends ConsumerWidget {
  const _SettlementsTeaser({required this.ownerMode});
  final bool ownerMode;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(settlementsProvider);
    final money = NumberFormat('#,##0');

    return Card(
      child: ListTile(
        leading: const Icon(Icons.account_balance_wallet_outlined),
        title: Text(ownerMode
            ? context.l10n.driverSettlements
            : context.l10n.settlements),
        subtitle: async.when(
          data: (items) {
            if (items.isEmpty) {
              return Text(
                ownerMode
                    ? context.l10n.noSettlementsYet
                    : context.l10n.noSettlementsYet,
              );
            }
            final latest = items.first;
            final name =
                ownerMode && (latest.driverName?.trim().isNotEmpty ?? false)
                    ? '${latest.driverName} · '
                    : '';
            return Text(
              context.l10n
                  .pkr(name, latest.status, money.format(latest.payable)),
            );
          },
          loading: () => Text(context.l10n.loading),
          error: (_, __) => Text(context.l10n.tapToOpen),
        ),
        trailing: const Icon(Icons.chevron_right),
        onTap: () => context.push('/finance'),
      ),
    );
  }
}

class _PeriodGrid extends StatelessWidget {
  const _PeriodGrid({required this.summary, required this.fmt});
  final EarningsSummary summary;
  final NumberFormat fmt;

  @override
  Widget build(BuildContext context) {
    return SgEqualHeightGrid(
      columns: 3,
      spacing: 10,
      children: [
        _MoneyTile(
          label: context.l10n.today2,
          amount: summary.today,
          color: AppColors.primary,
          fmt: fmt,
        ),
        _MoneyTile(
          label: context.l10n.thisWeek,
          amount: summary.thisWeek,
          color: AppColors.accent,
          fmt: fmt,
        ),
        _MoneyTile(
          label: context.l10n.thisMonth,
          amount: summary.thisMonth,
          color: AppColors.primaryLight,
          fmt: fmt,
        ),
      ],
    );
  }
}

class _MoneyTile extends StatelessWidget {
  const _MoneyTile({
    required this.label,
    required this.amount,
    required this.color,
    required this.fmt,
  });

  final String label;
  final double amount;
  final Color color;
  final NumberFormat fmt;

  @override
  Widget build(BuildContext context) {
    return Card(
      child: Container(
        constraints: const BoxConstraints(minHeight: 106),
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          mainAxisAlignment: MainAxisAlignment.spaceBetween,
          children: [
            SgFitText(
              child: Text(
                label,
                style: TextStyle(
                  fontSize: 12,
                  color: context.sg.textSecondary,
                ),
              ),
            ),
            const SizedBox(height: 8),
            Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              mainAxisSize: MainAxisSize.min,
              children: [
                Text(
                  'PKR',
                  style: TextStyle(
                    fontSize: 11,
                    color: color.withValues(alpha: 0.8),
                    fontWeight: FontWeight.w600,
                  ),
                ),
                // Money: shrink a long amount rather than cut digits off it.
                SgFitText(
                  minScale: 0.5,
                  child: Text(
                    fmt.format(amount),
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(
                      fontSize: 18,
                      fontWeight: FontWeight.w700,
                      color: color,
                    ),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

class _PaidPendingRow extends StatelessWidget {
  const _PaidPendingRow({required this.summary, required this.fmt});
  final EarningsSummary summary;
  final NumberFormat fmt;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          child: _StatusAmountCard(
            label: context.l10n.paid,
            amount: summary.paid,
            icon: Icons.check_circle_outline,
            color: AppColors.success,
            fmt: fmt,
          ),
        ),
        const SizedBox(width: 12),
        Expanded(
          child: _StatusAmountCard(
            label: context.l10n.pending,
            amount: summary.pending,
            icon: Icons.schedule,
            color: AppColors.warning,
            fmt: fmt,
          ),
        ),
      ],
    );
  }
}

class _StatusAmountCard extends StatelessWidget {
  const _StatusAmountCard({
    required this.label,
    required this.amount,
    required this.icon,
    required this.color,
    required this.fmt,
  });

  final String label;
  final double amount;
  final IconData icon;
  final Color color;
  final NumberFormat fmt;

  @override
  Widget build(BuildContext context) {
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Row(
          children: [
            Icon(icon, color: color, size: 28),
            const SizedBox(width: 10),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  SgFitText(
                    child: Text(
                      label,
                      style: TextStyle(
                        fontSize: 12,
                        color: context.sg.textSecondary,
                      ),
                    ),
                  ),
                  SgFitText(
                    minScale: 0.5,
                    child: Text(
                      'PKR ${fmt.format(amount)}',
                      style: TextStyle(
                        fontSize: 16,
                        fontWeight: FontWeight.w700,
                        color: color,
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _ChartCard extends StatelessWidget {
  const _ChartCard({required this.summary, required this.fmt});
  final EarningsSummary summary;
  final NumberFormat fmt;

  @override
  Widget build(BuildContext context) {
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              context.l10n.last7Days,
              style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 15),
            ),
            const SizedBox(height: 4),
            Text(
              context.l10n.pkrThisWeek(fmt.format(summary.thisWeek)),
              style: TextStyle(
                color: context.sg.textSecondary,
                fontSize: 12,
              ),
            ),
            const SizedBox(height: 16),
            SizedBox(
              height: 140,
              child: CustomPaint(
                painter: _BarChartPainter(days: summary.daily),
                child: const SizedBox.expand(),
              ),
            ),
            const SizedBox(height: 8),
            Row(
              mainAxisAlignment: MainAxisAlignment.spaceBetween,
              children: summary.daily
                  .map(
                    (d) => Text(
                      DateFormat('E').format(d.date).substring(0, 1),
                      style: TextStyle(
                        fontSize: 11,
                        color: context.sg.textSecondary,
                      ),
                    ),
                  )
                  .toList(),
            ),
          ],
        ),
      ),
    );
  }
}

class _BarChartPainter extends CustomPainter {
  _BarChartPainter({required this.days});
  final List<EarningsDay> days;

  @override
  void paint(Canvas canvas, Size size) {
    if (days.isEmpty) return;

    final maxVal =
        days.map((d) => d.amount).fold<double>(0, (a, b) => a > b ? a : b);
    final peak = maxVal <= 0 ? 1.0 : maxVal;
    final barWidth = size.width / (days.length * 1.8);
    final gap = barWidth * 0.8;
    final paint = Paint()
      ..color = AppColors.primaryLight
      ..style = PaintingStyle.fill;

    for (var i = 0; i < days.length; i++) {
      final h = (days[i].amount / peak) * size.height;
      final x = i * (barWidth + gap) + gap * 0.5;
      final rect = RRect.fromRectAndRadius(
        Rect.fromLTWH(
          x,
          size.height - h,
          barWidth,
          h < 2 && days[i].amount > 0 ? 2 : h,
        ),
        const Radius.circular(4),
      );
      canvas.drawRRect(rect, paint);
    }
  }

  @override
  bool shouldRepaint(covariant _BarChartPainter oldDelegate) =>
      oldDelegate.days != days;
}

class _BreakdownCard extends StatelessWidget {
  const _BreakdownCard({required this.summary, required this.fmt});
  final EarningsSummary summary;
  final NumberFormat fmt;

  @override
  Widget build(BuildContext context) {
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              context.l10n.breakdown,
              style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 15),
            ),
            const SizedBox(height: 12),
            _BreakdownRow(
              icon: Icons.route,
              label: context.l10n.completedTrips,
              value: '${summary.completedTripCount}',
            ),
            _BreakdownRow(
              icon: Icons.straighten,
              label: context.l10n.distance,
              value: '${summary.distanceKm.toStringAsFixed(1)} km',
            ),
            _BreakdownRow(
              icon: Icons.timer_outlined,
              label: context.l10n.hoursWorked,
              value: '${summary.hoursWorked.toStringAsFixed(1)} h',
            ),
            _BreakdownRow(
              icon: Icons.payments_outlined,
              label: context.l10n.allowancesRange,
              value: 'PKR ${fmt.format(summary.tripAllowances)}',
            ),
            _BreakdownRow(
              icon: Icons.local_gas_station,
              label: context.l10n.fuelCost,
              value: 'PKR ${fmt.format(summary.fuelCost)}',
              isLast: true,
            ),
          ],
        ),
      ),
    );
  }
}

class _BreakdownRow extends StatelessWidget {
  const _BreakdownRow({
    required this.icon,
    required this.label,
    required this.value,
    this.isLast = false,
  });

  final IconData icon;
  final String label;
  final String value;
  final bool isLast;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 10),
          child: Row(
            children: [
              Icon(icon, size: 20, color: p.textSecondary),
              const SizedBox(width: 12),
              Expanded(
                child: Text(
                  label,
                  style: TextStyle(color: p.textPrimary),
                ),
              ),
              Flexible(
                child: Text(
                  value,
                  textAlign: TextAlign.end,
                  style: TextStyle(
                    fontWeight: FontWeight.w600,
                    color: p.textPrimary,
                  ),
                ),
              ),
            ],
          ),
        ),
        if (!isLast) Divider(height: 1, color: p.border),
      ],
    );
  }
}

/// Weekend VIP trips needed to qualify for the chauffeur bonus.
/// Fleet policy value — move to the earnings payload once the backend
/// exposes the incentive target per tenant.
const int kWeekendVipTripTarget = 12;

/// Weekend (Sat/Sun) trips completed in the ISO week containing today,
/// taken from the real daily breakdown in the earnings payload.
int weekendVipTripsThisWeek(List<EarningsDay> daily) {
  final now = DateTime.now();
  final monday = DateTime(now.year, now.month, now.day)
      .subtract(Duration(days: now.weekday - 1));
  final nextMonday = monday.add(const Duration(days: 7));
  var count = 0;
  for (final day in daily) {
    final d = day.date.toLocal();
    final key = DateTime(d.year, d.month, d.day);
    if (key.isBefore(monday) || !key.isBefore(nextMonday)) continue;
    if (key.weekday == DateTime.saturday || key.weekday == DateTime.sunday) {
      count += day.tripCount;
    }
  }
  return count;
}

class _VipBonusCard extends StatelessWidget {
  const _VipBonusCard({required this.summary});
  final EarningsSummary summary;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final done = weekendVipTripsThisWeek(summary.daily);
    final target = kWeekendVipTripTarget;
    final remaining = (target - done).clamp(0, target);
    final reached = done >= target;
    final color = reached ? AppColors.success : AppColors.accent;

    return SgCard(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(Icons.workspace_premium_outlined, size: 20, color: color),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  context.l10n.earnWeekendBonusTitle,
                  style: TextStyle(
                    color: p.textPrimary,
                    fontWeight: FontWeight.w700,
                    fontSize: 14,
                  ),
                ),
              ),
              if (reached) StatusBadge('Qualified', color: AppColors.success),
            ],
          ),
          const SizedBox(height: 14),
          Row(
            crossAxisAlignment: CrossAxisAlignment.baseline,
            textBaseline: TextBaseline.alphabetic,
            children: [
              Text(
                '$done',
                style: TextStyle(
                  color: color,
                  fontSize: 28,
                  fontWeight: FontWeight.w800,
                  height: 1,
                ),
              ),
              Text(
                context.l10n.earnWeekendTripsOf(target),
                style: TextStyle(color: p.textSecondary, fontSize: 13),
              ),
            ],
          ),
          const SizedBox(height: 12),
          ClipRRect(
            borderRadius: BorderRadius.circular(AppRadii.pill),
            child: LinearProgressIndicator(
              value: target == 0 ? 0 : (done / target).clamp(0.0, 1.0),
              minHeight: 8,
              backgroundColor: color.withValues(alpha: 0.15),
              valueColor: AlwaysStoppedAnimation(color),
            ),
          ),
          const SizedBox(height: 10),
          Text(
            reached
                ? 'Target met for this week. Dispatch confirms the bonus at settlement.'
                : remaining == 1
                    ? '1 more weekend trip to qualify this week.'
                    : '$remaining more weekend trips to qualify this week.',
            style: TextStyle(color: p.textMuted, fontSize: 12),
          ),
        ],
      ),
    );
  }
}
