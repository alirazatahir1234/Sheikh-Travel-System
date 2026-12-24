import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/format/format.dart';
import '../../../core/l10n/l10n.dart';
import '../../../shared/widgets/open_location.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../alerts/data/gps_alerts_api.dart';
import '../../alerts/domain/gps_alert_models.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../../fleet/presentation/widgets/vehicle_comms_buttons.dart';
import '../data/sos_dispatch_api.dart';
import '../domain/sos_event.dart';

/// How often the list asks the server again while the screen is open.
const _sosRefresh = Duration(seconds: 20);

/// Key: true = open SOS, false = resolved ones.
final sosEventsProvider =
    FutureProvider.autoDispose.family<List<SosEvent>, bool>((ref, open) {
  if (open) {
    final timer = Timer(_sosRefresh, ref.invalidateSelf);
    ref.onDispose(timer.cancel);
  }
  return ref.watch(sosDispatchApiProvider).events(open: open);
});

/// SOS pressed on the tracker's own button: those are GPS alerts, not
/// driver-app SOS, so they come from the alerts list.
final trackerSosProvider =
    FutureProvider.autoDispose.family<List<GpsAlertEvent>, bool>((ref, open) {
  if (open) {
    final timer = Timer(_sosRefresh, ref.invalidateSelf);
    ref.onDispose(timer.cancel);
  }
  final api = ref.watch(gpsAlertsApiProvider);
  if (!open) {
    return api.listEvents(eventType: 'sos', status: 'resolved', pageSize: 50);
  }
  // No status sent: servers without the "open" filter answer it with an empty
  // list, which hid every open tracker SOS. Open ones are picked out here, so
  // an SOS somebody has only acknowledged stays on the list too.
  return api
      .listEvents(eventType: 'sos', pageSize: 200)
      .then((rows) => rows.where((e) => e.isOpen).toList());
});

/// Office view of every SOS: who, where, call the driver, resolve.
class SosDispatchScreen extends ConsumerStatefulWidget {
  const SosDispatchScreen({super.key});

  @override
  ConsumerState<SosDispatchScreen> createState() => _SosDispatchScreenState();
}

class _SosDispatchScreenState extends ConsumerState<SosDispatchScreen> {
  bool _open = true;
  final _busy = <int>{};

  Future<void> _resolve(SosEvent e) async {
    final l10n = context.l10n;
    final yes = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(e.driverName),
        content: Text(l10n.sosResolveConfirm),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: Text(l10n.cancel),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(ctx, true),
            child: Text(l10n.resolve),
          ),
        ],
      ),
    );
    if (yes != true || !mounted) return;
    setState(() => _busy.add(e.id));
    final messenger = ScaffoldMessenger.of(context);
    try {
      await ref.read(sosDispatchApiProvider).resolve(e.id);
      ref.invalidate(sosEventsProvider);
      messenger.showSnackBar(SnackBar(content: Text(l10n.sosMarkedResolved)));
    } catch (err) {
      messenger
          .showSnackBar(SnackBar(content: Text(ErrorHandler.message(err))));
    } finally {
      if (mounted) setState(() => _busy.remove(e.id));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final events = ref.watch(sosEventsProvider(_open));
    final trackers = ref.watch(trackerSosProvider(_open));
    final canResolve = ref
            .watch(fleetSessionProvider)
            ?.hasPermission(FleetPermissions.gpsAlertResolve) ??
        false;

    // Either list failing must be visible: an SOS must never be hidden
    // behind "No open SOS".
    final error = events.error ?? trackers.error;
    final loading = !events.hasValue && !events.hasError ||
        !trackers.hasValue && !trackers.hasError;
    final appSos = events.valueOrNull ?? const <SosEvent>[];
    final trackerSos = trackers.valueOrNull ?? const <GpsAlertEvent>[];

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: Text(l10n.sosAlertsTitle)),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
            child: SizedBox(
              width: double.infinity,
              child: SegmentedButton<bool>(
                showSelectedIcon: false,
                segments: [
                  ButtonSegment(value: true, label: Text(l10n.sosNeedsHelp)),
                  ButtonSegment(value: false, label: Text(l10n.resolved)),
                ],
                selected: {_open},
                onSelectionChanged: (s) => setState(() => _open = s.first),
              ),
            ),
          ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: () async {
                ref.invalidate(sosEventsProvider);
                ref.invalidate(trackerSosProvider);
                await ref
                    .read(sosEventsProvider(_open).future)
                    .then((_) {}, onError: (_) {});
              },
              child: ListView(
                physics: const AlwaysScrollableScrollPhysics(),
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                children: [
                  if (error != null)
                    SgErrorView(
                      message: ErrorHandler.message(error),
                      onRetry: () {
                        ref.invalidate(sosEventsProvider);
                        ref.invalidate(trackerSosProvider);
                      },
                    ),
                  if (loading)
                    const Padding(
                      padding: EdgeInsets.only(top: 48),
                      child: Center(child: SgBrandLoader()),
                    )
                  else if (error == null &&
                      appSos.isEmpty &&
                      trackerSos.isEmpty)
                    Padding(
                      padding: const EdgeInsets.only(top: 40),
                      child: SgEmptyState(
                        icon: Icons.verified_user_outlined,
                        title: _open ? l10n.noOpenSos : l10n.noResolvedSos,
                        subtitle: _open ? l10n.noOpenSosHint : null,
                      ),
                    ),
                  for (final e in appSos)
                    Padding(
                      padding: const EdgeInsets.only(bottom: 10),
                      child: _SosCard(
                        event: e,
                        busy: _busy.contains(e.id),
                        onResolve:
                            canResolve && e.isOpen ? () => _resolve(e) : null,
                      ),
                    ),
                  if (trackerSos.isNotEmpty) ...[
                    const SizedBox(height: 8),
                    SgSectionTitle(l10n.sosFromTrackers),
                    const SizedBox(height: 8),
                    for (final a in trackerSos)
                      Padding(
                        padding: const EdgeInsets.only(bottom: 10),
                        child: SgCard(
                          onTap: () => context.push('/alerts/${a.id}'),
                          child: Row(
                            children: [
                              const Icon(Icons.sos, color: AppColors.error),
                              const SizedBox(width: 10),
                              Expanded(
                                child: Text(
                                  a.vehicleLabel,
                                  style: const TextStyle(
                                      fontWeight: FontWeight.w700),
                                ),
                              ),
                              Text(
                                formatRelativeTime(a.timestamp, l10n: l10n),
                                style: TextStyle(
                                  fontSize: 12,
                                  color: context.sg.textMuted,
                                ),
                              ),
                            ],
                          ),
                        ),
                      ),
                  ],
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _SosCard extends StatelessWidget {
  const _SosCard({required this.event, required this.busy, this.onResolve});
  final SosEvent event;
  final bool busy;
  final VoidCallback? onResolve;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final p = context.sg;
    final e = event;
    final hasLocation = e.latitude != null && e.longitude != null;
    return SgCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(Icons.sos,
                  color: e.isOpen ? AppColors.error : AppColors.success),
              const SizedBox(width: 10),
              Expanded(
                child: Text(
                  e.driverName,
                  style: const TextStyle(
                      fontSize: 16, fontWeight: FontWeight.w800),
                ),
              ),
              const SizedBox(width: 8),
              Text(
                formatRelativeTime(e.createdAt, l10n: l10n),
                style: TextStyle(fontSize: 12, color: p.textMuted),
              ),
            ],
          ),
          if ((e.message ?? '').isNotEmpty) ...[
            const SizedBox(height: 6),
            Text(e.message!),
          ],
          if ((e.responderName ?? '').isNotEmpty) ...[
            const SizedBox(height: 6),
            Text(
              [
                l10n.sosResponder(e.responderName!),
                if (e.etaMinutes != null) '~${e.etaMinutes} min',
              ].join(' · '),
              style: TextStyle(color: p.textSecondary),
            ),
          ],
          if (!hasLocation) ...[
            const SizedBox(height: 6),
            Text(l10n.sosNoLocation, style: TextStyle(color: p.textMuted)),
          ],
          const SizedBox(height: 8),
          Wrap(
            spacing: 8,
            runSpacing: 4,
            children: [
              if (telUri(e.driverPhone) != null)
                FilledButton.tonalIcon(
                  onPressed: () => launchPhoneCall(e.driverPhone),
                  icon: const Icon(Icons.call, size: 18),
                  label: Text(l10n.callDriver),
                ),
              if (hasLocation)
                TextButton.icon(
                  onPressed: () =>
                      openLocation(context, e.latitude!, e.longitude!),
                  icon: const Icon(Icons.map_outlined, size: 18),
                  label: Text(l10n.openMap),
                ),
              if (onResolve != null)
                OutlinedButton(
                  onPressed: busy ? null : onResolve,
                  child: Text(l10n.resolve),
                ),
            ],
          ),
        ],
      ),
    );
  }
}
