import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:intl/intl.dart';
import '../../../../core/constants/app_theme.dart';
import '../../../../core/errors/error_handler.dart';
import '../../../../shared/widgets/sg_fit_text.dart';
import '../../../../shared/widgets/sg_ui.dart';
import '../../../../shared/widgets/sg_keyboard_fields.dart';
import '../../domain/alert_display.dart';
import '../alerts_notifier.dart';
import '../../../fleet/presentation/fleet_hub_notifier.dart'
    show vehicleDetailProvider;
import '../../../fleet/presentation/widgets/vehicle_comms_buttons.dart'
    show launchPhoneCall;
import '../../../../core/l10n/l10n.dart';

Future<void> showIncidentDetailSheet(
  BuildContext context,
  WidgetRef ref,
  int alertId,
) {
  return showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    backgroundColor: context.sg.surface,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
    ),
    builder: (_) => DraggableScrollableSheet(
      expand: false,
      initialChildSize: 0.92,
      minChildSize: 0.5,
      maxChildSize: 0.98,
      builder: (context, scrollController) => IncidentDetailSheet(
        alertId: alertId,
        scrollController: scrollController,
      ),
    ),
  );
}

void _showActionError(BuildContext context, Object error) {
  ScaffoldMessenger.of(context).showSnackBar(
    SnackBar(
      content: Text(ErrorHandler.message(error)),
      backgroundColor: AppColors.error,
    ),
  );
}

class IncidentDetailSheet extends ConsumerStatefulWidget {
  const IncidentDetailSheet({
    super.key,
    required this.alertId,
    this.scrollController,
  });

  final int alertId;
  final ScrollController? scrollController;

  @override
  ConsumerState<IncidentDetailSheet> createState() =>
      _IncidentDetailSheetState();
}

class _IncidentDetailSheetState extends ConsumerState<IncidentDetailSheet> {
  final _notes = TextEditingController();
  bool _busy = false;

  @override
  void dispose() {
    _notes.dispose();
    super.dispose();
  }

  Future<void> _withBusy(Future<void> Function() op) async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      await op();
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Color _sevColor(AlertDisplaySeverity s) => switch (s) {
        AlertDisplaySeverity.critical => AppColors.error,
        AlertDisplaySeverity.warning => AppColors.warning,
        AlertDisplaySeverity.resolved => AppColors.success,
        AlertDisplaySeverity.info => AppColors.info,
      };

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(alertDetailProvider(widget.alertId));
    final df = DateFormat('dd MMM yyyy, HH:mm');

    return async.when(
      loading: () => const Center(child: SgBrandLoader()),
      error: (e, _) => SgErrorView(
        message: ErrorHandler.message(e),
        onRetry: () => ref.invalidate(alertDetailProvider(widget.alertId)),
      ),
      data: (a) {
        final sev = alertDisplaySeverity(a);
        final hasMap = a.latitude != 0 || a.longitude != 0;
        final limit = parseSpeedLimitFromMessage(a.message);
        final timeline = alertTimelineNodes(a);
        final isDemo =
            ref.watch(alertsProvider).valueOrNull?.isDemo(a.id) ?? a.id < 0;

        final kb = MediaQuery.viewInsetsOf(context).bottom;
        return ListView(
          controller: widget.scrollController,
          padding: EdgeInsets.fromLTRB(16, 8, 16, 32 + kb),
          children: [
            Center(
              child: Container(
                width: 40,
                height: 4,
                margin: const EdgeInsets.only(bottom: 12),
                decoration: BoxDecoration(
                  color: context.sg.border,
                  borderRadius: BorderRadius.circular(99),
                ),
              ),
            ),
            Row(
              children: [
                Expanded(
                  child: Text(
                    alertTitle(a),
                    style: const TextStyle(
                      fontSize: 18,
                      fontWeight: FontWeight.w800,
                    ),
                  ),
                ),
                if (isDemo) const StatusBadge('DEMO', color: AppColors.primary),
              ],
            ),
            const SizedBox(height: 6),
            Text(
              a.message.trim().isNotEmpty ? a.message : alertDescription(a),
              style: TextStyle(
                color: context.sg.textSecondary,
                height: 1.35,
              ),
            ),
            const SizedBox(height: 10),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                StatusBadge(alertSeverityLabel(sev), color: _sevColor(sev)),
                StatusBadge(
                  a.status.toUpperCase(),
                  color: context.sg.textSecondary,
                ),
              ],
            ),
            const SizedBox(height: 16),
            if (hasMap)
              ClipRRect(
                borderRadius: BorderRadius.circular(AppRadii.md),
                child: SizedBox(
                  height: 200,
                  child: GoogleMap(
                    initialCameraPosition: CameraPosition(
                      target: LatLng(a.latitude, a.longitude),
                      zoom: 14,
                    ),
                    markers: {
                      Marker(
                        markerId: MarkerId('alert-${a.id}'),
                        position: LatLng(a.latitude, a.longitude),
                        infoWindow: InfoWindow(title: alertTitle(a)),
                      ),
                    },
                    circles: a.geofenceName != null
                        ? {
                            Circle(
                              circleId: CircleId('gf-${a.id}'),
                              center: LatLng(a.latitude, a.longitude),
                              radius: 250,
                              fillColor:
                                  AppColors.error.withValues(alpha: 0.12),
                              strokeColor: AppColors.error,
                              strokeWidth: 2,
                            ),
                          }
                        : {},
                    myLocationButtonEnabled: false,
                    zoomControlsEnabled: false,
                    liteModeEnabled: false,
                  ),
                ),
              )
            else
              SgCard(
                child: Text(
                  context.l10n.noGpsCoordinatesForThisIncident,
                  style: TextStyle(color: context.sg.textMuted),
                ),
              ),
            if (a.geofenceName != null) ...[
              const SizedBox(height: 8),
              Text(
                context.l10n.geofence(a.geofenceName ?? ''),
                style: TextStyle(
                  fontWeight: FontWeight.w600,
                  color: context.sg.textSecondary,
                ),
              ),
            ],
            const SizedBox(height: 16),
            Text(
              context.l10n.telemetry,
              style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15),
            ),
            const SizedBox(height: 8),
            SgEqualHeightGrid(
              columns: 2,
              children: [
                _MetricTile(
                  label: context.l10n.speedRecorded,
                  value:
                      a.speed > 0 ? '${a.speed.toStringAsFixed(0)} km/h' : '—',
                ),
                _MetricTile(
                  label: context.l10n.speedLimit,
                  value:
                      limit != null ? '${limit.toStringAsFixed(0)} km/h' : '—',
                ),
                _MetricTile(
                  label: context.l10n.coordinates,
                  value: hasMap
                      ? '${a.latitude.toStringAsFixed(4)}, ${a.longitude.toStringAsFixed(4)}'
                      : '—',
                ),
                _MetricTile(
                  label: context.l10n.detected,
                  value: df.format(a.timestamp.toLocal()),
                ),
              ],
            ),
            const SizedBox(height: 16),
            SgCard(
              child: Row(
                children: [
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          context.l10n.vehicleDriver,
                          style: const TextStyle(fontWeight: FontWeight.w800),
                        ),
                        const SizedBox(height: 8),
                        Text(
                          a.vehicleName ?? context.l10n.vehicle(a.vehicleId),
                        ),
                        if (a.driverName != null) ...[
                          const SizedBox(height: 4),
                          Text(
                            a.driverName!,
                            style: TextStyle(color: context.sg.textSecondary),
                          ),
                        ],
                      ],
                    ),
                  ),
                  // The alert carries no phone; the vehicle record has the
                  // assigned driver's. No phone → no button (never a guess).
                  if (!isDemo && a.vehicleId > 0)
                    _CallDriverButton(vehicleId: a.vehicleId),
                ],
              ),
            ),
            const SizedBox(height: 16),
            Text(
              context.l10n.incidentTimeline,
              style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15),
            ),
            const SizedBox(height: 8),
            ...timeline.map((n) {
              final c = _sevColor(n.severity);
              return Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Container(
                      width: 12,
                      height: 12,
                      margin: const EdgeInsets.only(top: 4),
                      decoration: BoxDecoration(
                        color: c,
                        shape: BoxShape.circle,
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            n.label,
                            style: const TextStyle(fontWeight: FontWeight.w700),
                          ),
                          Text(
                            df.format(n.at.toLocal()),
                            style: TextStyle(
                              fontSize: 12,
                              color: context.sg.textMuted,
                            ),
                          ),
                        ],
                      ),
                    ),
                  ],
                ),
              );
            }),
            if (a.resolutionNotes != null &&
                a.resolutionNotes!.trim().isNotEmpty) ...[
              const SizedBox(height: 8),
              SgCard(
                child: Text(context.l10n.priorNotes(a.resolutionNotes ?? '')),
              ),
            ],
            const SizedBox(height: 16),
            Text(
              context.l10n.dispatcherResolution,
              style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15),
            ),
            const SizedBox(height: 8),
            SgSheetTextFormField(
              controller: _notes,
              label: context.l10n.resolutionNotes,
              hint: context.l10n.resolutionNotes2,
              maxLines: 3,
              textCapitalization: TextCapitalization.sentences,
            ),
            const SizedBox(height: 12),
            if (a.isAssigned) ...[
              const SizedBox(height: 8),
              SgCard(
                child: Text(
                  context.l10n.assignedToAssignmentIsIndependentOf(
                      a.assignedToName ?? context.l10n.operatorLabel,
                      a.assignedAt != null
                          ? ' · ${df.format(a.assignedAt!.toLocal())}'
                          : ''),
                ),
              ),
            ],
            const SizedBox(height: 8),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                if ((a.canAcknowledge || isDemo) && !a.isAcknowledged)
                  FilledButton(
                    onPressed: _busy
                        ? null
                        : () => _withBusy(() async {
                              try {
                                await ref
                                    .read(alertsProvider.notifier)
                                    .acknowledge(a.id);
                                if (context.mounted) Navigator.pop(context);
                              } catch (e) {
                                if (context.mounted) {
                                  _showActionError(context, e);
                                }
                              }
                            }),
                    child: _busy
                        ? const SizedBox(
                            width: 16,
                            height: 16,
                            child: CircularProgressIndicator(strokeWidth: 2))
                        : Text(context.l10n.acknowledge),
                  ),
                if ((a.canAssign || isDemo) && a.isOpen)
                  OutlinedButton.icon(
                    onPressed: () async {
                      final controller = TextEditingController(
                        text: a.assignedToName ?? '',
                      );
                      final name = await showDialog<String>(
                        context: context,
                        builder: (ctx) => AlertDialog(
                          title: Text(context.l10n.assignAlert),
                          content: TextField(
                            controller: controller,
                            decoration: InputDecoration(
                              labelText: context.l10n.assigneeName,
                              hintText: context.l10n.eGSara,
                            ),
                            textCapitalization: TextCapitalization.words,
                            autofocus: true,
                          ),
                          actions: [
                            TextButton(
                              onPressed: () => Navigator.pop(ctx),
                              child: Text(context.l10n.cancel),
                            ),
                            FilledButton(
                              onPressed: () => Navigator.pop(
                                ctx,
                                controller.text.trim(),
                              ),
                              child: Text(context.l10n.assign),
                            ),
                          ],
                        ),
                      );
                      controller.dispose();
                      if (name == null || name.isEmpty) return;
                      try {
                        await ref.read(alertsProvider.notifier).assign(
                          ids: [a.id],
                          assignedToName: name,
                        );
                        if (context.mounted) {
                          ScaffoldMessenger.of(context).showSnackBar(
                            SnackBar(
                                content: Text(context.l10n.assignedTo(name))),
                          );
                        }
                      } catch (e) {
                        if (context.mounted) _showActionError(context, e);
                      }
                    },
                    icon: const Icon(Icons.person_add_alt_1_rounded, size: 18),
                    label: Text(context.l10n.assign),
                  ),
                if (a.canResolve || isDemo)
                  FilledButton.tonal(
                    onPressed: _busy
                        ? null
                        : () => _withBusy(() async {
                              try {
                                await ref.read(alertsProvider.notifier).resolve(
                                      a.id,
                                      notes: _notes.text.trim().isEmpty
                                          ? null
                                          : _notes.text.trim(),
                                    );
                                if (context.mounted) Navigator.pop(context);
                              } catch (e) {
                                if (context.mounted) {
                                  _showActionError(context, e);
                                }
                              }
                            }),
                    child: _busy
                        ? const SizedBox(
                            width: 16,
                            height: 16,
                            child: CircularProgressIndicator(strokeWidth: 2))
                        : Text(context.l10n.resolve),
                  ),
                if (a.canArchive || isDemo)
                  OutlinedButton(
                    onPressed: () async {
                      try {
                        await ref
                            .read(alertsProvider.notifier)
                            .archive(a.id, reason: _notes.text.trim());
                        if (context.mounted) Navigator.pop(context);
                      } catch (e) {
                        if (context.mounted) _showActionError(context, e);
                      }
                    },
                    child: Text(context.l10n.archive),
                  ),
              ],
            ),
          ],
        );
      },
    );
  }
}

/// "Call driver" for the alert's vehicle, using the assigned driver's phone
/// from the vehicle record. Renders nothing while loading, on error, or when
/// no phone is on file.
class _CallDriverButton extends ConsumerWidget {
  const _CallDriverButton({required this.vehicleId});
  final int vehicleId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final phone =
        ref.watch(vehicleDetailProvider(vehicleId)).valueOrNull?.driverPhone;
    if (phone == null || phone.trim().isEmpty) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsetsDirectional.only(start: 8),
      child: OutlinedButton.icon(
        onPressed: () => unawaited(launchPhoneCall(phone)),
        style: OutlinedButton.styleFrom(
          minimumSize: const Size(44, 44),
          foregroundColor: AppColors.primary,
        ),
        icon: const Icon(Icons.call_rounded, size: 18),
        label: Text(context.l10n.callDriver),
      ),
    );
  }
}

class _MetricTile extends StatelessWidget {
  const _MetricTile({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Container(
      // Same height as the old fixed 2.2 ratio at normal text; grows with it.
      constraints: const BoxConstraints(minHeight: 72),
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: context.sg.card,
        borderRadius: BorderRadius.circular(AppRadii.md),
        border: Border.all(color: context.sg.border),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          Text(
            label,
            style: TextStyle(fontSize: 11, color: context.sg.textMuted),
          ),
          const SizedBox(height: 4),
          Text(
            value,
            maxLines: 2,
            overflow: TextOverflow.ellipsis,
            style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 13),
          ),
        ],
      ),
    );
  }
}

/// Deep-link full-screen route wrapper around the same detail content.
class AlertDetailScreen extends ConsumerWidget {
  const AlertDetailScreen({super.key, required this.alertId});
  final int alertId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: Text(context.l10n.alert)),
      body: IncidentDetailSheet(alertId: alertId),
    );
  }
}
