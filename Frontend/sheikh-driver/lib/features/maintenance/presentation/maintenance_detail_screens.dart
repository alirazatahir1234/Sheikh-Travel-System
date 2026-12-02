import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/format/format.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../data/maintenance_api.dart';
import '../domain/work_order_stages.dart';
import 'maintenance_notifier.dart';
import '../../../core/l10n/l10n.dart';
import 'stage_gate_dialog.dart';


class MaintenanceRequestDetailScreen extends ConsumerStatefulWidget {
  const MaintenanceRequestDetailScreen({super.key, required this.requestId});
  final int requestId;

  @override
  ConsumerState<MaintenanceRequestDetailScreen> createState() =>
      _MaintenanceRequestDetailScreenState();
}

class _MaintenanceRequestDetailScreenState
    extends ConsumerState<MaintenanceRequestDetailScreen> {
  bool _busy = false;

  Future<void> _run(Future<void> Function() action, {String? ok}) async {
    setState(() => _busy = true);
    try {
      await action();
      ref.invalidate(maintenanceRequestProvider(widget.requestId));
      await ref.read(maintenanceHubProvider.notifier).refresh();
      if (mounted && ok != null) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(ok)));
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ErrorHandler.message(e))),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _reject() async {
    final reason = await showSgTextEntrySheet(
      context,
      title: context.l10n.rejectionReason,
      hint: context.l10n.whyIsThisRequestRejected,
      maxLines: 3,
    );
    if (reason == null || reason.trim().isEmpty || !mounted) return;
    await _run(
      () => ref.read(maintenanceApiProvider).rejectRequest(
            widget.requestId,
            reason: reason.trim(),
          ),
      ok: context.l10n.requestRejected,
    );
  }

  Future<void> _convert() async {
    await _run(() async {
      final woId = await ref
          .read(maintenanceApiProvider)
          .convertRequest(widget.requestId);
      if (mounted) {
        unawaited(context.push('/fleet/maintenance/work-orders/$woId'));
      }
    }, ok: context.l10n.convertedToWorkOrder);
  }

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(maintenanceRequestProvider(widget.requestId));
    final session = ref.watch(fleetSessionProvider);
    final canApprove = session?.hasPermission(
          FleetPermissions.maintenanceRequestApprove,
        ) ??
        false;
    final canConvert = session?.hasPermission(
          FleetPermissions.maintenanceWorkOrderManage,
        ) ??
        false;
    final df = DateFormat('dd MMM yyyy');

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: Text(context.l10n.serviceRequest)),
      body: async.when(
        loading: () => const Center(child: SgBrandLoader()),
        error: (e, _) => SgErrorView(
          message: ErrorHandler.message(e),
          onRetry: () =>
              ref.invalidate(maintenanceRequestProvider(widget.requestId)),
        ),
        data: (r) => ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.all(16),
          children: [
            SgCard(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(
                          r.requestNumber,
                          style: const TextStyle(
                            fontSize: 18,
                            fontWeight: FontWeight.w800,
                          ),
                        ),
                      ),
                      StatusBadge(r.status),
                    ],
                  ),
                  const SizedBox(height: 8),
                  Text(r.description),
                ],
              ),
            ),
            const SizedBox(height: 12),
            SgCard(
              child: Column(
                children: [
                  _Row(
                    context.l10n.vehicleIdLabel,
                    r.vehicleName ?? r.vehicleRegistration ?? '#${r.vehicleId}',
                  ),
                  _Row(context.l10n.driver, r.driverName ?? '—'),
                  _Row(context.l10n.type, r.requestType),
                  _Row(context.l10n.category, r.issueCategory),
                  _Row(context.l10n.priority, r.priority),
                  _Row(context.l10n.date, df.format(r.requestDate.toLocal())),
                  if (r.breakdownLocation != null &&
                      r.breakdownLocation!.isNotEmpty)
                    _Row(context.l10n.location, r.breakdownLocation!),
                  if (r.driverRemarks != null && r.driverRemarks!.isNotEmpty)
                    _Row(context.l10n.driverNotes, r.driverRemarks!),
                  if (r.branchName != null) _Row(context.l10n.branch2, r.branchName!),
                  if (r.workOrderId != null)
                    _Row(context.l10n.workOrder, '#${r.workOrderId}'),
                  if (r.approvedBy != null)
                    _Row(
                      context.l10n.approved,
                      '${r.approvedBy}${r.approvedAt != null ? ' · ${df.format(r.approvedAt!.toLocal())}' : ''}',
                    ),
                  if (r.rejectionReason != null)
                    _Row(context.l10n.rejection, r.rejectionReason!),
                  if (r.rejectedBy != null) _Row(context.l10n.rejectedBy, r.rejectedBy!),
                ],
              ),
            ),
            if (r.vehicleId > 0) ...[
              const SizedBox(height: 12),
              OutlinedButton(
                onPressed: () => context.push('/fleet/vehicles/${r.vehicleId}'),
                child: Text(context.l10n.openVehicle),
              ),
            ],
            if (r.workOrderId != null) ...[
              const SizedBox(height: 8),
              OutlinedButton(
                onPressed: () => context.push(
                  '/fleet/maintenance/work-orders/${r.workOrderId}',
                ),
                child: Text(context.l10n.openWorkOrder),
              ),
            ],
            if (!_busy &&
                (canApprove || canConvert) &&
                (r.canApprove || r.canConvert)) ...[
              const SizedBox(height: 16),
              if (canApprove && r.canApprove) ...[
                FilledButton(
                  onPressed: () => _run(
                    () => ref
                        .read(maintenanceApiProvider)
                        .approveRequest(widget.requestId),
                    ok: context.l10n.requestApproved,
                  ),
                  child: Text(context.l10n.approve),
                ),
                const SizedBox(height: 8),
                OutlinedButton(
                  onPressed: _reject,
                  child: Text(context.l10n.reject),
                ),
              ],
              if (canConvert && r.canConvert) ...[
                const SizedBox(height: 8),
                FilledButton.tonal(
                  onPressed: _convert,
                  child: Text(context.l10n.convertToWorkOrder),
                ),
              ],
            ],
            if (_busy) ...[
              const SizedBox(height: 16),
              const Center(child: SgBrandLoader()),
            ],
          ],
        ),
      ),
    );
  }
}

class WorkOrderDetailScreen extends ConsumerStatefulWidget {
  const WorkOrderDetailScreen({super.key, required this.workOrderId});
  final int workOrderId;

  @override
  ConsumerState<WorkOrderDetailScreen> createState() =>
      _WorkOrderDetailScreenState();
}

class _WorkOrderDetailScreenState extends ConsumerState<WorkOrderDetailScreen> {
  bool _busy = false;

  /// Every move goes through the server's stage gate; a refusal lists what is missing.
  Future<void> _run(Future<void> Function(MaintenanceApi api) move, String done) async {
    setState(() => _busy = true);
    try {
      await move(ref.read(maintenanceApiProvider));
      ref.invalidate(workOrderProvider(widget.workOrderId));
      await ref.read(maintenanceHubProvider.notifier).refresh();
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(done)));
      }
    } on StageGateRefusal catch (r) {
      if (mounted) await showStageGateDialog(context, r);
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ErrorHandler.message(e))),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(workOrderProvider(widget.workOrderId));
    final session = ref.watch(fleetSessionProvider);
    final canManage = session?.hasPermission(
          FleetPermissions.maintenanceWorkOrderManage,
        ) ??
        false;
    final canApprove = session?.hasPermission(
          FleetPermissions.maintenanceRequestApprove,
        ) ??
        false;
    final df = DateFormat('dd MMM yyyy');

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: Text(context.l10n.workOrder)),
      body: async.when(
        loading: () => const Center(child: SgBrandLoader()),
        error: (e, _) => SgErrorView(
          message: ErrorHandler.message(e),
          onRetry: () => ref.invalidate(workOrderProvider(widget.workOrderId)),
        ),
        data: (w) => ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.all(16),
          children: [
            SgCard(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(
                          w.workOrderNumber,
                          style: const TextStyle(
                            fontSize: 18,
                            fontWeight: FontWeight.w800,
                          ),
                        ),
                      ),
                      StatusBadge(workOrderStageLabel(w.status), color: AppColors.statusColor(w.status == 'Closed' ? 'Completed' : w.status == 'Cancelled' ? 'Cancelled' : 'InProgress')),
                    ],
                  ),
                  if (w.serviceTypeName != null) ...[
                    const SizedBox(height: 6),
                    Text(w.serviceTypeName!),
                  ],
                  if (w.notes != null && w.notes!.isNotEmpty) ...[
                    const SizedBox(height: 8),
                    Text(
                      w.notes!,
                      style: TextStyle(color: context.sg.textSecondary),
                    ),
                  ],
                ],
              ),
            ),
            const SizedBox(height: 12),
            SgCard(
              child: Column(
                children: [
                  _Row(
                    context.l10n.vehicleIdLabel,
                    w.vehicleName ?? w.vehicleRegistration ?? '#${w.vehicleId}',
                  ),
                  if (w.driverName != null) _Row(context.l10n.driver, w.driverName!),
                  _Row(context.l10n.workshop, w.workshopName ?? '—'),
                  _Row(context.l10n.technician, w.technicianName ?? '—'),
                  _Row(context.l10n.priority, w.priority ?? '—'),
                  _Row(context.l10n.type, w.maintenanceType ?? '—'),
                  _Row(context.l10n.labor, formatPkr(w.laborCost)),
                  _Row(context.l10n.parts, formatPkr(w.partsCost)),
                  _Row(context.l10n.totalCost2, formatPkr(w.totalCost)),
                  _Row(context.l10n.created, df.format(w.createdAt.toLocal())),
                  if (w.startDate != null)
                    _Row(context.l10n.start, df.format(w.startDate!.toLocal())),
                  if (w.estimatedCompletionDate != null)
                    _Row(
                      'ETA',
                      df.format(w.estimatedCompletionDate!.toLocal()),
                    ),
                  if (w.completedAt != null)
                    _Row(context.l10n.completed, df.format(w.completedAt!.toLocal())),
                  if (w.technicianNotes != null &&
                      w.technicianNotes!.isNotEmpty)
                    _Row(context.l10n.techNotes, w.technicianNotes!),
                ],
              ),
            ),
            if (w.partsUsage.isNotEmpty) ...[
              const SizedBox(height: 12),
              Text(
                context.l10n.partsUsed,
                style: const TextStyle(fontWeight: FontWeight.w800),
              ),
              const SizedBox(height: 8),
              SgCard(
                child: Column(
                  children: w.partsUsage
                      .map(
                        (p) => Padding(
                          padding: const EdgeInsets.symmetric(vertical: 6),
                          child: Row(
                            children: [
                              Expanded(
                                child: Text(
                                  '${p.partName} × ${p.quantity}',
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w600,
                                  ),
                                ),
                              ),
                              Text(formatPkr(p.totalCost)),
                            ],
                          ),
                        ),
                      )
                      .toList(),
                ),
              ),
            ],
            if (w.vehicleId > 0) ...[
              const SizedBox(height: 12),
              OutlinedButton(
                onPressed: () => context.push('/fleet/vehicles/${w.vehicleId}'),
                child: Text(context.l10n.openVehicle),
              ),
            ],
            if (w.requestId != null) ...[
              const SizedBox(height: 8),
              OutlinedButton(
                onPressed: () => context.push(
                  '/fleet/maintenance/requests/${w.requestId}',
                ),
                child: Text(context.l10n.openServiceRequest),
              ),
            ],
            if (canManage && w.canComplete && !_busy) ...[
              const SizedBox(height: 16),
              if (nextWorkOrderStage(w.status) == 'Approved' && canApprove)
                FilledButton(
                  onPressed: () => _run((api) => api.approveWorkOrder(w.id), 'Approval recorded'),
                  child: const Text('Approve estimate'),
                )
              else if (nextWorkOrderStage(w.status) case final next? when next != 'Approved')
                FilledButton(
                  onPressed: () => _run((api) => api.advanceWorkOrder(w.id), 'Moved to ${workOrderStageLabel(next)}'),
                  child: Text('Move to ${workOrderStageLabel(next)}'),
                ),
              const SizedBox(height: 8),
              OutlinedButton(
                onPressed: () async {
                  final reason = await askCancelReason(context);
                  if (reason != null) await _run((api) => api.cancelWorkOrder(w.id, reason), 'Work order cancelled');
                },
                child: Text(context.l10n.cancel),
              ),
            ],
            if (_busy) ...[
              const SizedBox(height: 16),
              const Center(child: SgBrandLoader()),
            ],
          ],
        ),
      ),
    );
  }
}

class _Row extends StatelessWidget {
  const _Row(this.label, this.value);
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 6),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 110,
            child: Text(
              label,
              style: TextStyle(color: context.sg.textMuted, fontSize: 13),
            ),
          ),
          Expanded(
            child: Text(
              value,
              style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 13),
            ),
          ),
        ],
      ),
    );
  }
}
