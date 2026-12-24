import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../features/auth/data/auth_repository.dart';
import '../../../features/auth/data/session_scope.dart';
import '../../../features/auth/domain/auth_models.dart';
import '../../../core/security/pii_mask.dart';
import '../../../features/bookings/presentation/dispatch_pickers.dart';
import '../../../features/fleet/presentation/fleet_hub_notifier.dart';
import '../../../features/fleet/presentation/platform_company_filter.dart';
import '../../../features/fleet/presentation/widgets/vehicle_comms_buttons.dart';
import '../../../shared/widgets/owner_ui.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../data/drivers_api.dart';
import '../domain/driver_models.dart';
import '../domain/driver_roster_view.dart';
import 'drivers_notifier.dart';
import '../../../core/l10n/l10n.dart';

final driverAssignmentsProvider =
    FutureProvider.autoDispose.family<List<DriverAssignment>, int>((ref, id) {
  return ref.watch(driversApiProvider).assignments(id);
});

/// Scores for the owner's line on this page. Kept longer than the driver
/// itself: the server takes long to rank everybody.
final _driverRanksProvider =
    FutureProvider.autoDispose<Map<int, DriverRankItem>>((ref) async {
  if (ref.keepAliveForSessionFor(const Duration(minutes: 10)) == null) {
    return const {};
  }
  ref.watch(platformCompanyFilterProvider);
  return rankByDriverId(await ref.read(driversApiProvider).ranking());
});

class DriverDetailScreen extends ConsumerStatefulWidget {
  const DriverDetailScreen({super.key, required this.driverId});
  final int driverId;

  @override
  ConsumerState<DriverDetailScreen> createState() => _DriverDetailScreenState();
}

class _DriverDetailScreenState extends ConsumerState<DriverDetailScreen> {
  bool _assignInFlight = false;

  int get driverId => widget.driverId;

  bool _isVerified(DriverDetail d) =>
      (d.verificationStatus ?? '').toLowerCase() == 'verified';

  Future<void> _assignVehicle(DriverDetail driver) async {
    if (_assignInFlight) return;

    final block = driverAssignmentBlockReason(
      isActive: driver.isActive,
      status: driver.status,
      licenseExpired: driver.licenseExpired,
      verificationStatus: driver.verificationStatus,
      requireVerified: true,
    );
    if (block != null) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(block)),
        );
      }
      return;
    }

    final isReassign = driver.assignedVehicleId != null;
    if (isReassign) {
      final ok = await showDialog<bool>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(context.l10n.reassignVehicle),
          content: Text(
            context.l10n.replaceWithAnotherVehicle(driver.assignedVehicleName ??
                driver.assignedVehicleRegistration ??
                context.l10n.currentVehicle),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(ctx, false),
              child: Text(context.l10n.cancel),
            ),
            FilledButton(
              onPressed: () => Navigator.pop(ctx, true),
              child: Text(context.l10n.continueLabel),
            ),
          ],
        ),
      );
      if (ok != true || !mounted) return;
    }

    final vehicleId = await pickVehicleId(
      context,
      ref,
      pickerContext: AssignPickerContext.driver,
      currentDriverId: driverId,
      filterAssignableOnly: true,
      warnOnOccupied: true,
    );
    if (vehicleId == null || !mounted) return;

    setState(() => _assignInFlight = true);
    try {
      final api = ref.read(driversApiProvider);
      if (isReassign) {
        await api.transferVehicle(driverId, vehicleId);
      } else {
        await api.assignVehicle(driverId, vehicleId);
      }
      _invalidate(vehicleId: vehicleId);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(isReassign
                ? context.l10n.vehicleTransferred
                : context.l10n.vehicleAssigned),
          ),
        );
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ErrorHandler.message(e))),
        );
      }
    } finally {
      if (mounted) setState(() => _assignInFlight = false);
    }
  }

  Future<void> _unassignVehicle() async {
    if (_assignInFlight) return;
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(context.l10n.unassignVehicle),
        content: Text(context.l10n.thisDriverWillHaveNoAssigned),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: Text(context.l10n.cancel),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(ctx, true),
            child: Text(context.l10n.unassign),
          ),
        ],
      ),
    );
    if (ok != true) return;
    setState(() => _assignInFlight = true);
    try {
      final prevVehicleId = ref
          .read(driverDetailProvider(driverId))
          .valueOrNull
          ?.assignedVehicleId;
      await ref.read(driversApiProvider).unassignVehicle(driverId);
      _invalidate(vehicleId: prevVehicleId);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.l10n.vehicleUnassigned)),
        );
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ErrorHandler.message(e))),
        );
      }
    } finally {
      if (mounted) setState(() => _assignInFlight = false);
    }
  }

  void _invalidate({int? vehicleId}) {
    ref.invalidate(driverDetailProvider(driverId));
    ref.invalidate(driversHubProvider);
    ref.invalidate(driverPerformanceProvider(driverId));
    ref.invalidate(driverViolationsProvider(driverId));
    ref.invalidate(driverAttendanceProvider(driverId));
    ref.invalidate(driverDocumentsProvider(driverId));
    ref.invalidate(driverAssignmentsProvider(driverId));
    ref.invalidate(fleetHubProvider);
    if (vehicleId != null) {
      ref.invalidate(vehicleDetailProvider(vehicleId));
    }
  }

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(driverDetailProvider(driverId));
    final session = ref.watch(fleetSessionProvider);
    final canManage =
        session?.hasPermission(FleetPermissions.driverManageStatus) ?? false;
    final canAssign =
        session?.hasPermission(FleetPermissions.driverAssign) ?? false;
    final canPerf =
        session?.hasPermission(FleetPermissions.driverViewPerformance) ?? false;
    final p = context.sg;

    return Scaffold(
      backgroundColor: p.surface,
      appBar: AppBar(
        title: Text(context.l10n.driver),
        actions: [
          if (canManage)
            PopupMenuButton<String>(
              tooltip: context.l10n.updateStatus,
              onSelected: (status) async {
                final messenger = ScaffoldMessenger.of(context);
                // Read before the await: the menu's context may be gone after.
                final l10n = context.l10n;
                try {
                  await ref
                      .read(driversApiProvider)
                      .updateStatus(driverId, status);
                  _invalidate();
                  if (mounted) {
                    messenger.showSnackBar(
                      SnackBar(content: Text(l10n.status2(status))),
                    );
                  }
                } catch (e) {
                  if (mounted) {
                    messenger.showSnackBar(
                      SnackBar(content: Text(ErrorHandler.message(e))),
                    );
                  }
                }
              },
              itemBuilder: (_) => [
                PopupMenuItem(
                    value: 'Available', child: Text(context.l10n.available)),
                PopupMenuItem(
                    value: 'OnTrip', child: Text(context.l10n.onTrip)),
                PopupMenuItem(
                    value: 'OffDuty', child: Text(context.l10n.offDuty)),
                PopupMenuItem(
                    value: 'OnLeave', child: Text(context.l10n.onLeave)),
                PopupMenuItem(
                    value: 'Suspended', child: Text(context.l10n.suspended)),
              ],
            ),
        ],
      ),
      body: async.when(
        loading: () => ListView(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
          children: const [
            SgSkeleton(height: 120, radius: AppRadii.lg),
            SizedBox(height: 14),
            SgSkeleton(height: 24, width: 160, radius: AppRadii.sm),
            SizedBox(height: 8),
            SgSkeleton(height: 140, radius: AppRadii.lg),
            SizedBox(height: 14),
            SgSkeleton(height: 24, width: 120, radius: AppRadii.sm),
            SizedBox(height: 8),
            SgSkeleton(height: 160, radius: AppRadii.lg),
          ],
        ),
        error: (e, _) => SgErrorView(
          message: ErrorHandler.message(e),
          onRetry: () => ref.invalidate(driverDetailProvider(driverId)),
        ),
        data: (d) {
          final df = DateFormat('dd MMM yyyy');
          final tf = DateFormat('dd MMM, HH:mm');
          final displayName = d.fullName.trim().isEmpty
              ? context.l10n.driver
              : d.fullName.trim();
          final verified = _isVerified(d);
          final assignBlock = driverAssignmentBlockReason(
            isActive: d.isActive,
            status: d.status,
            licenseExpired: d.licenseExpired,
            verificationStatus: d.verificationStatus,
            requireVerified: true,
          );
          final licenseColor = d.licenseExpired
              ? AppColors.error
              : d.licenseExpiringSoon
                  ? AppColors.warning
                  : null;
          return RefreshIndicator(
            color: AppColors.primary,
            onRefresh: () async {
              _invalidate(vehicleId: d.assignedVehicleId);
              await ref.read(driverDetailProvider(driverId).future);
            },
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: EdgeInsets.fromLTRB(
                16,
                8,
                16,
                28 + MediaQuery.of(context).padding.bottom,
              ),
              children: [
                if (session?.isOwnerTracking ?? false) _OwnerTop(driver: d),
                SgCard(
                  padding: const EdgeInsets.all(18),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          SgAvatar(label: displayName, size: 56),
                          const SizedBox(width: 14),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  displayName,
                                  style: Theme.of(context)
                                      .textTheme
                                      .titleLarge
                                      ?.copyWith(
                                        fontWeight: FontWeight.w800,
                                        letterSpacing: -0.3,
                                        color: p.textPrimary,
                                      ),
                                ),
                                if (d.driverCode != null) ...[
                                  const SizedBox(height: 2),
                                  Text(
                                    d.driverCode!,
                                    style: TextStyle(
                                      fontSize: 13,
                                      fontWeight: FontWeight.w500,
                                      color: p.textMuted,
                                    ),
                                  ),
                                ],
                                const SizedBox(height: 8),
                                Wrap(
                                  spacing: 8,
                                  runSpacing: 6,
                                  children: [
                                    StatusBadge(d.status),
                                    if (d.verificationStatus != null &&
                                        d.verificationStatus!.isNotEmpty)
                                      StatusBadge(
                                        d.verificationStatus!,
                                        color: verified
                                            ? AppColors.success
                                            : AppColors.warning,
                                      ),
                                    if (d.gpsOnline)
                                      const StatusBadge(
                                        'GPS online',
                                        color: AppColors.success,
                                      ),
                                  ],
                                ),
                              ],
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 16),
                      Divider(height: 1, color: p.divider),
                      const SizedBox(height: 12),
                      _ContactLine(
                        icon: Icons.phone_outlined,
                        value: d.phone,
                      ),
                      if (d.email != null && d.email!.isNotEmpty) ...[
                        const SizedBox(height: 8),
                        _ContactLine(
                          icon: Icons.mail_outline_rounded,
                          value: d.email!,
                        ),
                      ],
                    ],
                  ),
                ),
                const SizedBox(height: 18),
                SgSectionTitle(
                  context.l10n.licenseCompliance,
                  subtitle: context.l10n.documentsAndVerification,
                ),
                const SizedBox(height: 8),
                SgCard(
                  padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
                  child: Column(
                    children: [
                      SgDetailRow(context.l10n.license, d.licenseNumber,
                          showDivider: true),
                      SgDetailRow(
                        context.l10n.expiry,
                        d.licenseExpiryDate != null
                            ? df.format(d.licenseExpiryDate!.toLocal())
                            : '—',
                        showDivider: true,
                      ),
                      SgDetailRow(
                        context.l10n.licenseStatus,
                        d.licenseExpired
                            ? context.l10n.expired
                            : d.licenseExpiringSoon
                                ? context.l10n.expiringSoon
                                : context.l10n.valid,
                        valueColor: licenseColor,
                        showDivider: true,
                      ),
                      SgDetailRow(
                        context.l10n.verification,
                        d.verificationStatus ?? '—',
                        showDivider: true,
                      ),
                      SgDetailRow(
                        'CNIC',
                        (session?.hasRole(FleetRole.superAdmin) ?? false)
                            ? (d.cnic ?? '—')
                            : maskTail(d.cnic),
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 18),
                SgSectionTitle(
                  context.l10n.assignment,
                  subtitle: context.l10n.vehicleBranchAvailability,
                ),
                const SizedBox(height: 8),
                SgCard(
                  padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
                  onTap: d.assignedVehicleId != null
                      ? () =>
                          context.push('/fleet/vehicles/${d.assignedVehicleId}')
                      : null,
                  child: Column(
                    children: [
                      SgDetailRow(
                        context.l10n.vehicleIdLabel,
                        d.assignedVehicleName ??
                            d.assignedVehicleRegistration ??
                            context.l10n.unassigned,
                        showDivider: true,
                      ),
                      SgDetailRow(
                        context.l10n.plate,
                        d.assignedVehicleRegistration ?? '—',
                        showDivider: true,
                      ),
                      SgDetailRow(
                        context.l10n.branch2,
                        d.branchName ?? '—',
                        showDivider: true,
                      ),
                      SgDetailRow(
                        'GPS',
                        d.gpsOnline
                            ? context.l10n.online
                            : context.l10n.offline,
                        valueColor:
                            d.gpsOnline ? AppColors.success : p.textMuted,
                        showDivider: true,
                      ),
                      SgDetailRow(
                        context.l10n.availability,
                        d.availabilityBucket ?? '—',
                        showDivider: true,
                      ),
                      SgDetailRow(
                        context.l10n.rating,
                        d.rating != null ? d.rating!.toStringAsFixed(1) : '—',
                      ),
                    ],
                  ),
                ),
                if (canAssign) ...[
                  const SizedBox(height: 12),
                  if (assignBlock != null)
                    Padding(
                      padding: const EdgeInsets.only(bottom: 10),
                      child: Container(
                        width: double.infinity,
                        padding: const EdgeInsets.symmetric(
                          horizontal: 12,
                          vertical: 10,
                        ),
                        decoration: BoxDecoration(
                          color: AppColors.warning.withValues(alpha: 0.10),
                          borderRadius: BorderRadius.circular(AppRadii.md),
                          border: Border.all(
                            color: AppColors.warning.withValues(alpha: 0.28),
                          ),
                        ),
                        child: Text(
                          assignBlock,
                          style: const TextStyle(
                            fontSize: 12,
                            color: AppColors.warning,
                            fontWeight: FontWeight.w600,
                          ),
                        ),
                      ),
                    ),
                  Row(
                    children: [
                      Expanded(
                        child: FilledButton.icon(
                          onPressed: _assignInFlight || assignBlock != null
                              ? null
                              : () => _assignVehicle(d),
                          icon: _assignInFlight
                              ? const SizedBox(
                                  width: 18,
                                  height: 18,
                                  child: CircularProgressIndicator(
                                    strokeWidth: 2,
                                  ),
                                )
                              : const Icon(Icons.local_shipping_outlined),
                          label: Text(
                            d.assignedVehicleId != null
                                ? context.l10n.reassign
                                : context.l10n.assign,
                          ),
                        ),
                      ),
                      if (d.assignedVehicleId != null) ...[
                        const SizedBox(width: 10),
                        Expanded(
                          child: OutlinedButton.icon(
                            onPressed:
                                _assignInFlight ? null : _unassignVehicle,
                            icon: const Icon(Icons.link_off_outlined),
                            label: Text(context.l10n.unassign),
                          ),
                        ),
                      ],
                    ],
                  ),
                ],
                const SizedBox(height: 18),
                SgSectionTitle(
                  context.l10n.assignmentHistory,
                  subtitle: context.l10n.recentVehicleTransfers,
                ),
                const SizedBox(height: 8),
                _AssignmentsHistoryCard(driverId: driverId, df: df),
                if (canPerf) ...[
                  const SizedBox(height: 18),
                  SgSectionTitle(context.l10n.performance),
                  const SizedBox(height: 8),
                  _PerformanceCard(driverId: driverId),
                  const SizedBox(height: 18),
                  SgSectionTitle(context.l10n.violations),
                  const SizedBox(height: 8),
                  _ViolationsCard(driverId: driverId, df: df),
                  const SizedBox(height: 18),
                  SgSectionTitle(context.l10n.attendance30Days),
                  const SizedBox(height: 8),
                  _AttendanceCard(driverId: driverId, tf: tf),
                ],
                const SizedBox(height: 18),
                SgSectionTitle(context.l10n.documents),
                const SizedBox(height: 8),
                _DocumentsCard(driverId: driverId, df: df),
                const SizedBox(height: 18),
                SgSectionTitle(context.l10n.profile),
                const SizedBox(height: 8),
                SgCard(
                  padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
                  child: Column(
                    children: [
                      SgDetailRow(context.l10n.address, d.address ?? '—',
                          showDivider: true),
                      SgDetailRow(
                        context.l10n.hireDate,
                        d.hireDate != null
                            ? df.format(d.hireDate!.toLocal())
                            : '—',
                        showDivider: true,
                      ),
                      SgDetailRow(
                        context.l10n.experience,
                        d.yearsExperience != null
                            ? '${d.yearsExperience} yrs'
                            : '—',
                        showDivider: true,
                      ),
                      SgDetailRow(
                        context.l10n.emergency,
                        [
                          d.emergencyContactName,
                          d.emergencyContact,
                        ]
                            .whereType<String>()
                            .where((s) => s.isNotEmpty)
                            .join(' · ')
                            .ifEmpty('—'),
                      ),
                    ],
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

/// Call button and safety score, above the page for owners.
class _OwnerTop extends ConsumerWidget {
  const _OwnerTop({required this.driver});
  final DriverDetail driver;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final session = ref.watch(fleetSessionProvider);
    // The ranking is a GPS report, so the server asks for GPS.View too.
    final canSeeScore = session != null &&
        session.hasPermission(FleetPermissions.driverViewPerformance) &&
        session.hasPermission(FleetPermissions.gpsView);
    final ranks =
        canSeeScore ? ref.watch(_driverRanksProvider).valueOrNull : null;
    final score = ranks?[driver.id]?.safetyScore;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (telUri(driver.phone) != null) ...[
          OwnerButton(
            label: context.l10n.owCallName(driver.fullName),
            icon: Icons.call_rounded,
            big: true,
            onPressed: () => unawaited(ownerCall(context, driver.phone)),
          ),
          const SizedBox(height: 12),
        ],
        if (score != null) ...[
          Text(
            '${context.l10n.owSafetyScore}: $score',
            style: OwnerText.body(context),
          ),
          const SizedBox(height: 12),
        ],
      ],
    );
  }
}

class _AssignmentsHistoryCard extends ConsumerWidget {
  const _AssignmentsHistoryCard({required this.driverId, required this.df});
  final int driverId;
  final DateFormat df;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(driverAssignmentsProvider(driverId));
    final palette = context.sg;
    return async.when(
      loading: () => const SgCard(
        child: Center(child: SgProgressLoader(size: SgLoaderSize.sm)),
      ),
      error: (_, __) => SgCard(
        child:
            SgInlineEmpty(message: context.l10n.assignmentHistoryUnavailable),
      ),
      data: (items) {
        if (items.isEmpty) {
          return SgCard(
            child: SgInlineEmpty(message: context.l10n.noAssignmentHistoryYet),
          );
        }
        final visible = items.take(8).toList();
        return SgCard(
          padding: const EdgeInsets.fromLTRB(14, 6, 14, 6),
          child: Column(
            children: [
              for (var i = 0; i < visible.length; i++) ...[
                if (i > 0) Divider(height: 1, color: palette.divider),
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 10),
                  child: Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      SgIconWell(
                        icon: Icons.swap_horiz_outlined,
                        color: visible[i].status.toLowerCase() == 'active'
                            ? AppColors.success
                            : AppColors.primary,
                        size: 34,
                      ),
                      const SizedBox(width: 10),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              visible[i].vehicleLabel,
                              style: TextStyle(
                                fontWeight: FontWeight.w600,
                                color: palette.textPrimary,
                              ),
                            ),
                            const SizedBox(height: 2),
                            Text(
                              [
                                visible[i].assignmentType,
                                visible[i].status,
                                df.format(visible[i].startAt.toLocal()),
                                if (visible[i].endAt != null)
                                  '→ ${df.format(visible[i].endAt!.toLocal())}',
                              ].join(' · '),
                              style: TextStyle(
                                fontSize: 12,
                                height: 1.35,
                                color: palette.textSecondary,
                              ),
                            ),
                          ],
                        ),
                      ),
                      StatusBadge(visible[i].status),
                    ],
                  ),
                ),
              ],
            ],
          ),
        );
      },
    );
  }
}

class _ContactLine extends StatelessWidget {
  const _ContactLine({required this.icon, required this.value});
  final IconData icon;
  final String value;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Row(
      children: [
        Icon(icon, size: 16, color: p.textMuted),
        const SizedBox(width: 8),
        Expanded(
          child: Text(
            value,
            style: TextStyle(
              fontWeight: FontWeight.w600,
              fontSize: 14,
              color: p.textPrimary,
            ),
          ),
        ),
      ],
    );
  }
}

class _PerformanceCard extends ConsumerWidget {
  const _PerformanceCard({required this.driverId});
  final int driverId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(driverPerformanceProvider(driverId));
    return async.when(
      loading: () => const SgCard(
        child: Center(child: SgProgressLoader(size: SgLoaderSize.sm)),
      ),
      error: (_, __) => SgCard(
        child: SgInlineEmpty(message: context.l10n.performanceUnavailable),
      ),
      data: (p) {
        if (p == null) {
          return SgCard(
            child: SgInlineEmpty(message: context.l10n.performanceUnavailable),
          );
        }
        return SgCard(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
          child: Column(
            children: [
              SgDetailRow(
                context.l10n.trips,
                '${p.completedTrips} / ${p.totalTrips}',
                showDivider: true,
              ),
              SgDetailRow(
                context.l10n.completion,
                '${p.completionRate.toStringAsFixed(0)}%',
                showDivider: true,
              ),
              SgDetailRow(
                context.l10n.revenue,
                p.totalRevenue.toStringAsFixed(0),
                showDivider: true,
              ),
              SgDetailRow(
                context.l10n.violations,
                '${p.violationCount}',
                showDivider: true,
              ),
              SgDetailRow(
                context.l10n.presentDays,
                '${p.attendancePresentCount}',
                showDivider: true,
              ),
              SgDetailRow(
                context.l10n.rating,
                p.rating != null ? p.rating!.toStringAsFixed(1) : '—',
              ),
            ],
          ),
        );
      },
    );
  }
}

class _ViolationsCard extends ConsumerWidget {
  const _ViolationsCard({required this.driverId, required this.df});
  final int driverId;
  final DateFormat df;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(driverViolationsProvider(driverId));
    final palette = context.sg;
    return async.when(
      loading: () => const SgCard(
        child: Center(child: SgProgressLoader(size: SgLoaderSize.sm)),
      ),
      error: (_, __) => SgCard(
        child: SgInlineEmpty(message: context.l10n.noViolationsLoaded),
      ),
      data: (items) {
        if (items.isEmpty) {
          return SgCard(
            child: SgInlineEmpty(
              message: context.l10n.noViolationsOnRecord,
              icon: Icons.check_circle_outline_rounded,
            ),
          );
        }
        final visible = items.take(8).toList();
        return SgCard(
          padding: const EdgeInsets.fromLTRB(14, 6, 14, 6),
          child: Column(
            children: [
              for (var i = 0; i < visible.length; i++) ...[
                if (i > 0) Divider(height: 1, color: palette.divider),
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 10),
                  child: Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      const SgIconWell(
                        icon: Icons.report_outlined,
                        color: AppColors.error,
                        size: 34,
                      ),
                      const SizedBox(width: 10),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              visible[i].violationType,
                              style: TextStyle(
                                fontWeight: FontWeight.w600,
                                color: palette.textPrimary,
                              ),
                            ),
                            const SizedBox(height: 2),
                            Text(
                              [
                                visible[i].severity,
                                df.format(visible[i].occurredAt.toLocal()),
                                visible[i].status,
                                if (visible[i].description != null &&
                                    visible[i].description!.isNotEmpty)
                                  visible[i].description!,
                              ].join(' · '),
                              style: TextStyle(
                                fontSize: 12,
                                height: 1.35,
                                color: palette.textSecondary,
                              ),
                            ),
                          ],
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ],
          ),
        );
      },
    );
  }
}

class _AttendanceCard extends ConsumerWidget {
  const _AttendanceCard({required this.driverId, required this.tf});
  final int driverId;
  final DateFormat tf;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(driverAttendanceProvider(driverId));
    final palette = context.sg;
    return async.when(
      loading: () => const SgCard(
        child: Center(child: SgProgressLoader(size: SgLoaderSize.sm)),
      ),
      error: (_, __) => SgCard(
        child: SgInlineEmpty(message: context.l10n.noAttendanceLoaded),
      ),
      data: (items) {
        if (items.isEmpty) {
          return SgCard(
            child: SgInlineEmpty(message: context.l10n.noAttendanceRecords),
          );
        }
        final visible = items.take(10).toList();
        return SgCard(
          padding: const EdgeInsets.fromLTRB(14, 6, 14, 6),
          child: Column(
            children: [
              for (var i = 0; i < visible.length; i++) ...[
                if (i > 0) Divider(height: 1, color: palette.divider),
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 10),
                  child: Row(
                    children: [
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              DateFormat('dd MMM yyyy')
                                  .format(visible[i].attendanceDate.toLocal()),
                              style: TextStyle(
                                fontWeight: FontWeight.w600,
                                color: palette.textPrimary,
                              ),
                            ),
                            const SizedBox(height: 2),
                            Text(
                              [
                                visible[i].status,
                                if (visible[i].checkInAt != null)
                                  'in ${tf.format(visible[i].checkInAt!.toLocal())}',
                                if (visible[i].checkOutAt != null)
                                  'out ${tf.format(visible[i].checkOutAt!.toLocal())}',
                              ].join(' · '),
                              style: TextStyle(
                                fontSize: 12,
                                color: palette.textSecondary,
                              ),
                            ),
                          ],
                        ),
                      ),
                      StatusBadge(visible[i].status),
                    ],
                  ),
                ),
              ],
            ],
          ),
        );
      },
    );
  }
}

class _DocumentsCard extends ConsumerWidget {
  const _DocumentsCard({required this.driverId, required this.df});
  final int driverId;
  final DateFormat df;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(driverDocumentsProvider(driverId));
    final palette = context.sg;
    return async.when(
      loading: () => const SgCard(
        child: Center(child: SgProgressLoader(size: SgLoaderSize.sm)),
      ),
      error: (_, __) => SgCard(
        child: SgInlineEmpty(message: context.l10n.noDocumentsLoaded),
      ),
      data: (items) {
        if (items.isEmpty) {
          return SgCard(
            child: SgInlineEmpty(message: context.l10n.noDocumentsOnFile),
          );
        }
        return SgCard(
          padding: const EdgeInsets.fromLTRB(14, 6, 14, 6),
          child: Column(
            children: [
              for (var i = 0; i < items.length; i++) ...[
                if (i > 0) Divider(height: 1, color: palette.divider),
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 10),
                  child: Row(
                    children: [
                      SgIconWell(
                        icon: Icons.description_outlined,
                        color: items[i].isExpired
                            ? AppColors.error
                            : items[i].isExpiringSoon
                                ? AppColors.warning
                                : AppColors.primary,
                        size: 34,
                      ),
                      const SizedBox(width: 10),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              items[i].documentType,
                              style: TextStyle(
                                fontWeight: FontWeight.w600,
                                color: palette.textPrimary,
                              ),
                            ),
                            const SizedBox(height: 2),
                            Text(
                              [
                                items[i].status,
                                if (items[i].expiryDate != null)
                                  'exp ${df.format(items[i].expiryDate!.toLocal())}',
                                if (items[i].isExpired)
                                  'EXPIRED'
                                else if (items[i].isExpiringSoon)
                                  'expiring soon',
                              ].join(' · '),
                              style: TextStyle(
                                fontSize: 12,
                                color: items[i].isExpired
                                    ? AppColors.error
                                    : items[i].isExpiringSoon
                                        ? AppColors.warning
                                        : palette.textSecondary,
                              ),
                            ),
                          ],
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ],
          ),
        );
      },
    );
  }
}

extension on String {
  String ifEmpty(String fallback) => isEmpty ? fallback : this;
}
