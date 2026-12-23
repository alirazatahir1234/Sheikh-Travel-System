import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../../../shared/widgets/sg_ui.dart';
import 'ops_trips_notifier.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/l10n/ui_text.dart';

class OpsTripsScreen extends ConsumerStatefulWidget {
  const OpsTripsScreen({super.key});

  @override
  ConsumerState<OpsTripsScreen> createState() => _OpsTripsScreenState();
}

class _OpsTripsScreenState extends ConsumerState<OpsTripsScreen> {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      unawaited(ref.read(opsTripsProvider.notifier).refresh());
    });
  }

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(opsTripsProvider);
    final df = DateFormat('dd MMM · HH:mm');

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Text(context.l10n.trips),
        actions: [
          IconButton(
            icon: const Icon(Icons.refresh_rounded),
            onPressed: () => ref.read(opsTripsProvider.notifier).refresh(),
          ),
        ],
      ),
      body: async.when(
        loading: () => const Center(child: SgBrandLoader()),
        error: (e, _) => SgErrorView(
          message: ErrorHandler.message(e),
          onRetry: () => ref.read(opsTripsProvider.notifier).refresh(),
        ),
        data: (state) {
          final visible = state.visible;
          return RefreshIndicator(
            color: AppColors.primary,
            onRefresh: () => ref.read(opsTripsProvider.notifier).refresh(),
            child: CustomScrollView(
              slivers: [
                SliverToBoxAdapter(
                  child: Padding(
                    padding: const EdgeInsets.fromLTRB(16, 8, 16, 4),
                    child: Row(
                      children: [
                        _Mini(context.l10n.total, '${state.dashboard.total}'),
                        _Mini(context.l10n.scheduled,
                            '${state.dashboard.scheduled}'),
                        _Mini(
                            context.l10n.live, '${state.dashboard.inProgress}'),
                        _Mini(
                            context.l10n.done, '${state.dashboard.completed}'),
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
                            label: Text(context.l10n.all),
                            selected:
                                !state.liveOnly && state.statusFilter == null,
                            onSelected: (_) => ref
                                .read(opsTripsProvider.notifier)
                                .clearFilters(),
                          ),
                        ),
                        Padding(
                          padding: const EdgeInsetsDirectional.only(end: 8),
                          child: FilterChip(
                            label: Text(context.l10n.liveBoard),
                            selected: state.liveOnly,
                            onSelected: (v) => ref
                                .read(opsTripsProvider.notifier)
                                .setLiveOnly(v),
                          ),
                        ),
                        for (final s in const [
                          'Scheduled',
                          'DriverAssigned',
                          'Started',
                          'Enroute',
                          'Completed',
                          'Cancelled',
                        ])
                          Padding(
                            padding: const EdgeInsetsDirectional.only(end: 8),
                            child: FilterChip(
                              label: Text(trUi(context.l10n, s)),
                              selected:
                                  !state.liveOnly && state.statusFilter == s,
                              onSelected: (_) => ref
                                  .read(opsTripsProvider.notifier)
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
                      hintText: context.l10n.searchTripCustomerDriver,
                      onChanged: (v) =>
                          ref.read(opsTripsProvider.notifier).setSearch(v),
                    ),
                  ),
                ),
                if (visible.isEmpty)
                  SliverFillRemaining(
                    hasScrollBody: false,
                    child: Center(
                      child: Padding(
                        padding: const EdgeInsets.all(24),
                        child: Column(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Text(
                              state.liveOnly || state.statusFilter != null
                                  ? context.l10n.noTripsMatchThisFilter
                                  : context.l10n.noTripsFound,
                              textAlign: TextAlign.center,
                              style: const TextStyle(
                                fontSize: 16,
                                fontWeight: FontWeight.w600,
                              ),
                            ),
                            if (state.liveOnly ||
                                state.statusFilter != null) ...[
                              const SizedBox(height: 12),
                              FilledButton(
                                onPressed: () => ref
                                    .read(opsTripsProvider.notifier)
                                    .clearFilters(),
                                child: Text(context.l10n.showAllTrips),
                              ),
                            ],
                          ],
                        ),
                      ),
                    ),
                  )
                else
                  SliverPadding(
                    padding: const EdgeInsets.fromLTRB(16, 0, 16, 24),
                    sliver: SliverList.builder(
                      itemCount: visible.length,
                      itemBuilder: (_, i) {
                        final t = visible[i];
                        return SgCard(
                          margin: const EdgeInsets.only(bottom: 10),
                          onTap: () => context.push('/trips/${t.id}'),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Expanded(
                                    child: Text(
                                      t.tripNumber,
                                      style: const TextStyle(
                                        fontWeight: FontWeight.w800,
                                        fontSize: 15,
                                      ),
                                    ),
                                  ),
                                  StatusBadge(t.status),
                                ],
                              ),
                              const SizedBox(height: 4),
                              Text(
                                t.customerName ?? context.l10n.customer2,
                                style: TextStyle(
                                  color: context.sg.textSecondary,
                                  fontSize: 13,
                                ),
                              ),
                              const SizedBox(height: 6),
                              Text(
                                df.format(t.plannedStart.toLocal()),
                                style: TextStyle(
                                  fontSize: 12,
                                  color: context.sg.textMuted,
                                ),
                              ),
                              if (t.driverName != null ||
                                  t.vehicleName != null) ...[
                                const SizedBox(height: 6),
                                Text(
                                  [
                                    if (t.driverName != null) t.driverName!,
                                    if (t.vehicleName != null) t.vehicleName!,
                                  ].join(' · '),
                                  style: const TextStyle(fontSize: 12),
                                ),
                              ],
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
              fontWeight: FontWeight.w800,
              fontSize: 16,
            ),
          ),
          Text(
            label,
            style: TextStyle(fontSize: 11, color: context.sg.textMuted),
          ),
        ],
      ),
    );
  }
}
