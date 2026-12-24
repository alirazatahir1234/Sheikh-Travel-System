import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_fit_text.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../../../shared/widgets/sg_ui.dart';
import 'bookings_notifier.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/l10n/ui_text.dart';

class BookingsQueueScreen extends ConsumerWidget {
  const BookingsQueueScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(bookingsProvider);
    final df = DateFormat('dd MMM · HH:mm');

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Text(context.l10n.bookings),
        actions: [
          IconButton(
            icon: const Icon(Icons.refresh_rounded),
            onPressed: () => ref.read(bookingsProvider.notifier).refresh(),
          ),
        ],
      ),
      body: async.when(
        loading: () => const Center(child: SgBrandLoader()),
        error: (e, _) => SgErrorView(
          message: '$e',
          onRetry: () => ref.read(bookingsProvider.notifier).refresh(),
        ),
        data: (state) {
          final visible = state.visible;
          return RefreshIndicator(
            color: AppColors.primary,
            onRefresh: () => ref.read(bookingsProvider.notifier).refresh(),
            child: CustomScrollView(
              slivers: [
                SliverToBoxAdapter(
                  child: Padding(
                    padding: const EdgeInsets.fromLTRB(16, 8, 16, 4),
                    child: Row(
                      children: [
                        _Mini(context.l10n.queue,
                            '${state.pendingCount + state.confirmedCount}'),
                        _Mini(context.l10n.pending, '${state.pendingCount}'),
                        _Mini(
                            context.l10n.confirmed, '${state.confirmedCount}'),
                        _Mini(context.l10n.unassigned,
                            '${state.unassignedCount}'),
                      ],
                    ),
                  ),
                ),
                SliverToBoxAdapter(
                  child: SizedBox(
                    height: 48,
                    child: ListView(
                      scrollDirection: Axis.horizontal,
                      padding: const EdgeInsets.symmetric(horizontal: 16),
                      children: [
                        Padding(
                          padding: const EdgeInsetsDirectional.only(end: 8),
                          child: FilterChip(
                            label: Text(context.l10n.dispatchQueue),
                            selected: state.queueOnly,
                            onSelected: (v) => ref
                                .read(bookingsProvider.notifier)
                                .setQueueOnly(v),
                          ),
                        ),
                        for (final s in const [
                          'Pending',
                          'Confirmed',
                          'Started',
                          'Completed',
                          'Cancelled',
                        ])
                          Padding(
                            padding: const EdgeInsetsDirectional.only(end: 8),
                            child: FilterChip(
                              label: Text(trUi(context.l10n, s)),
                              selected: state.statusFilter == s,
                              onSelected: (_) => ref
                                  .read(bookingsProvider.notifier)
                                  .setStatusFilter(s),
                            ),
                          ),
                      ],
                    ),
                  ),
                ),
                SliverToBoxAdapter(
                  child: Padding(
                    padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
                    child: SgSearchField(
                      hintText: context.l10n.searchBookingCustomerRoute,
                      onChanged: (v) =>
                          ref.read(bookingsProvider.notifier).setSearch(v),
                    ),
                  ),
                ),
                if (visible.isEmpty)
                  SliverFillRemaining(
                    hasScrollBody: false,
                    child: SgEmptyState(
                      icon: Icons.event_note_outlined,
                      title: context.l10n.noBookingsInQueue,
                      subtitle: context.l10n.newOrFilteredBookingsWillAppear,
                    ),
                  )
                else
                  SliverPadding(
                    padding: const EdgeInsets.fromLTRB(16, 0, 16, 24),
                    sliver: SliverList.builder(
                      itemCount: visible.length,
                      itemBuilder: (_, i) {
                        final b = visible[i];
                        return SgCard(
                          margin: const EdgeInsets.only(bottom: 10),
                          onTap: () => context.push('/bookings/${b.id}'),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Expanded(
                                    child: Text(
                                      b.bookingNumber,
                                      style: const TextStyle(
                                        fontWeight: FontWeight.w800,
                                        fontSize: 15,
                                      ),
                                    ),
                                  ),
                                  StatusBadge(b.status),
                                ],
                              ),
                              const SizedBox(height: 4),
                              Text(
                                b.customerName ??
                                    context.l10n.customer(b.customerId),
                                style: const TextStyle(
                                  fontWeight: FontWeight.w600,
                                ),
                              ),
                              Text(
                                '${b.routeName ?? context.l10n.route} · '
                                '${df.format(b.pickupTime.toLocal())}',
                                style: TextStyle(
                                  fontSize: 12,
                                  color: context.sg.textSecondary,
                                ),
                              ),
                              const SizedBox(height: 6),
                              Text(
                                [
                                  b.driverName ?? context.l10n.noDriver,
                                  b.vehicleName ?? context.l10n.noVehicle,
                                  '${b.passengerCount} pax',
                                ].join(' · '),
                                style: TextStyle(
                                  fontSize: 12,
                                  color: b.isUnassigned
                                      ? AppColors.error
                                      : context.sg.textMuted,
                                  fontWeight: b.isUnassigned
                                      ? FontWeight.w600
                                      : FontWeight.w400,
                                ),
                              ),
                            ],
                          ),
                        );
                      },
                    ),
                  ),
              ],
            ),
          );
        },
      ),
    );
  }
}

class _Mini extends StatelessWidget {
  const _Mini(this.label, this.value);
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Expanded(
      child: Column(
        children: [
          Text(
            value,
            style: const TextStyle(
              fontSize: 16,
              fontWeight: FontWeight.w800,
              color: AppColors.primary,
            ),
          ),
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 2),
            child: SgFitText(
              child: Text(
                label,
                textAlign: TextAlign.center,
                style: TextStyle(fontSize: 11, color: context.sg.textMuted),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
