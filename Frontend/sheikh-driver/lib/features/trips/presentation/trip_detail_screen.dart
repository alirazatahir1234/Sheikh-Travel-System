import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../../../core/api/dio_client.dart';
import '../../gps/presentation/background_location_disclosure.dart';
import '../../gps/services/background_gps_tracker.dart';
import '../../gps/services/trip_tracking.dart';
import '../domain/trip_model.dart';
import 'trips_notifier.dart';
import 'widgets/trip_map_preview.dart';

class TripDetailScreen extends ConsumerStatefulWidget {
  const TripDetailScreen({
    super.key,
    required this.tripId,
    this.isBookingId = false,
  });
  final int tripId;

  /// True for `/trips/<id>?kind=booking`: [tripId] is a booking id.
  final bool isBookingId;

  @override
  ConsumerState<TripDetailScreen> createState() => _TripDetailScreenState();
}

class _TripDetailScreenState extends ConsumerState<TripDetailScreen> {
  /// Last version of this trip seen in the list. Completed and declined
  /// trips leave the driver list, so this keeps the screen (and its pending
  /// payment / tracking work) alive and shows a "finished" state instead of
  /// a bare "Trip not found".
  Trip? _lastSeen;

  @override
  Widget build(BuildContext context) {
    final tripsAsync = ref.watch(tripsProvider);
    return tripsAsync.when(
      skipLoadingOnRefresh: true,
      skipLoadingOnReload: true,
      loading: () => const Scaffold(body: Center(child: SgBrandLoader())),
      error: (e, _) => Scaffold(
        appBar: AppBar(),
        body: SgErrorView(message: ErrorHandler.message(e)),
      ),
      data: (trips) {
        final trip = trips
            .where(
              (t) => t.matchesRoute(widget.tripId, booking: widget.isBookingId),
            )
            .firstOrNull;
        if (trip != null) _lastSeen = trip;
        final shown = trip ?? _lastSeen;
        if (shown == null) {
          return Scaffold(
            appBar: AppBar(title: const Text('Trip details')),
            body: SgEmptyState(
              icon: Icons.search_off_rounded,
              title: 'Trip not found',
              subtitle:
                  'It may have been finished, cancelled or given to another driver.',
              actionLabel: 'Back to trips',
              onAction: () => context.go('/trips'),
            ),
          );
        }
        return _TripDetailContent(
          trip: shown,
          closed: trip == null,
          others: trips.where((t) => !identical(t, trip)).toList(),
        );
      },
    );
  }
}

class _TripDetailContent extends ConsumerStatefulWidget {
  const _TripDetailContent({
    required this.trip,
    required this.closed,
    required this.others,
  });
  final Trip trip;

  /// The trip has left the driver list (finished, declined or reassigned).
  final bool closed;

  /// The driver's other trips, to block taking a second trip at once.
  final List<Trip> others;

  @override
  ConsumerState<_TripDetailContent> createState() => _TripDetailContentState();
}

class _TripDetailContentState extends ConsumerState<_TripDetailContent> {
  bool _busy = false;

  /// Complete / Reject done from this screen (null when the trip left the
  /// list for another reason, e.g. dispatch cancelled it).
  String? _finishedBy;
  bool _finishedOffline = false;

  Trip get trip => widget.trip;

  Future<void> _run(String action, {String? reason}) async {
    if (_busy) return;
    // Decide before the call: a completed trip leaves the list, so the
    // refreshed list can no longer say whether payment is due.
    final paymentDue = action == 'Complete' && trip.paymentRequired;
    final paymentPath = '/trips/${trip.actionId}/collect-payment';
    final router = GoRouter.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _busy = true);
    try {
      final offlineMsg = await ref.read(tripsProvider.notifier).advance(
            trip.actionId,
            action,
            reason: reason,
            kind: trip.actionIdKind,
          );
      if (action == 'Complete' || action == 'Reject') {
        _finishedBy = action;
        _finishedOffline = offlineMsg != null;
      }
      final message = offlineMsg ?? _successMessage(action);
      messenger.showSnackBar(
        SnackBar(
          content: Text(message),
          backgroundColor:
              offlineMsg != null ? AppColors.warning : AppColors.success,
        ),
      );
      await _syncTracking(action);
      if (paymentDue && offlineMsg == null) {
        router.push(paymentPath);
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(ErrorHandler.message(e)),
            backgroundColor: AppColors.error,
          ),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// Tracking follows the trip: it starts when the trip starts and stops when
  /// it is completed or declined (also when the action was queued offline).
  Future<void> _syncTracking(String action) async {
    final tracker = BackgroundGpsTracker.instance;
    if (tripActionEndsTracking(action)) {
      await stopTripTracking(tracker: tracker, trip: trip);
      return;
    }
    if (!tripActionStartsTracking(action)) return;
    final err = await startTripTracking(
      tracker: tracker,
      trip: trip,
      dio: ref.read(dioProvider),
      onBackgroundLocationDisclosure: () async {
        if (!mounted) return false;
        return showBackgroundLocationDisclosure(context);
      },
    );
    if (err != null && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text('Trip started, but tracking is off: $err'),
          backgroundColor: AppColors.error,
        ),
      );
    }
  }

  String _successMessage(String action) => switch (action) {
        'Accept' || 'Start' => 'Trip accepted. Navigate to pickup.',
        'Arrived' => 'Arrived at pickup. Notify passenger to board.',
        'Onboard' => 'Passenger onboard. Navigate to drop-off.',
        'Complete' => 'Trip completed successfully.',
        'Reject' => 'Trip declined.',
        _ => '$action successful',
      };

  /// Complete asks first and takes optional remarks (tolls, waiting time…).
  Future<void> _confirmComplete(Trip latest) async {
    if (_busy || !latest.canComplete) return;
    final remarks = await showDialog<String>(
      context: context,
      builder: (_) => const _CompleteTripDialog(),
    );
    if (remarks != null && mounted) {
      await _run('Complete', reason: remarks.isEmpty ? null : remarks);
    }
  }

  Future<void> _confirmReject(Trip latest) async {
    if (_busy || !latest.canReject) return;
    final reason = await showSgTextEntrySheet(
      context,
      title: 'Reason for rejection',
      hint: 'Why are you rejecting this trip?',
      textCapitalization: TextCapitalization.sentences,
      maxLines: 3,
    );
    if (reason != null && reason.isNotEmpty && mounted) {
      await _run('Reject', reason: reason);
    }
  }

  /// Opens in-app Google Maps navigation (Routes polyline + turn-by-turn CTA).
  Future<void> _openNavigate(Trip latest) async {
    if (_busy) return;
    context.push(latest.routePath('/navigate'));
  }

  Widget _buildClosed(BuildContext context) {
    final (title, subtitle) = switch (_finishedBy) {
      'Complete' => (
          'Trip completed',
          _finishedOffline
              ? 'Saved on this phone. It will be sent when you are back online.'
              : 'Good work. This trip is now closed.',
        ),
      'Reject' => (
          'Trip declined',
          _finishedOffline
              ? 'Saved on this phone. It will be sent when you are back online.'
              : 'Dispatch has been told.',
        ),
      _ => (
          'Trip no longer active',
          'It was finished, cancelled or given to another driver.',
        ),
    };
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: Text(trip.bookingNumber)),
      body: SgEmptyState(
        icon: _finishedBy == 'Reject'
            ? Icons.cancel_outlined
            : Icons.check_circle_outline,
        title: title,
        subtitle: subtitle,
        actionLabel: 'Back to trips',
        onAction: () => context.go('/trips'),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    if (widget.closed) return _buildClosed(context);
    final latest = trip;
    // One trip at a time: while another trip is under way, Accept is replaced
    // by a link to that trip (the server refuses it too).
    final activeOther = latest.canAccept
        ? widget.others.where((t) => t.isInProgress).firstOrNull
        : null;

    final status = latest.lifecycleStatusName.isNotEmpty
        ? latest.lifecycleStatusName
        : latest.statusName;
    final pickup = latest.pickupAddress?.isNotEmpty == true
        ? latest.pickupAddress!
        : latest.routeName;
    final drop = latest.dropoffAddress?.isNotEmpty == true
        ? latest.dropoffAddress!
        : 'Drop-off';

    Widget? primaryCta;
    if (!latest.isCompleted && !latest.isCancelled) {
      if (latest.canAccept && activeOther != null) {
        primaryCta = _ActiveTripNotice(
          active: activeOther,
          onOpen: () => context.push(activeOther.routePath()),
        );
      } else if (latest.canAccept) {
        primaryCta = SgPrimaryButton(
          label: 'Accept trip',
          loading: _busy,
          onPressed: _busy ? null : () => _run('Accept'),
        );
      } else if (latest.canArrive) {
        primaryCta = SgPrimaryButton(
          label: 'Arrived at pickup',
          icon: Icons.place_outlined,
          loading: _busy,
          onPressed: _busy ? null : () => _run('Arrived'),
        );
      } else if (latest.canOnboard) {
        primaryCta = SgPrimaryButton(
          label: 'Start trip',
          icon: Icons.play_arrow_rounded,
          loading: _busy,
          onPressed: _busy ? null : () => _run('Onboard'),
        );
      } else if (latest.canComplete) {
        primaryCta = SgPrimaryButton(
          label: 'Complete trip',
          icon: Icons.check_circle_outline,
          loading: _busy,
          onPressed: _busy ? null : () => _confirmComplete(latest),
        );
      }
    }

    final showNavigate =
        !latest.isCompleted && !latest.isCancelled && latest.canNavigate;
    final showReject =
        !latest.isCompleted && !latest.isCancelled && latest.canReject;
    final showSticky =
        _busy || primaryCta != null || showNavigate || showReject;

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: const Text('Trip details'),
        actions: [
          IconButton(
            tooltip: 'Emergency SOS',
            icon: const Icon(Icons.sos, color: AppColors.error),
            onPressed: () => context.push('/sos'),
          ),
        ],
      ),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 16),
        children: [
          SgCard(
            padding: const EdgeInsets.all(AppSpacing.md),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Expanded(
                      child: Text(
                        latest.bookingNumber,
                        style: Theme.of(context).textTheme.titleLarge?.copyWith(
                              color: context.sg.textPrimary,
                              fontWeight: FontWeight.w800,
                            ),
                      ),
                    ),
                    StatusBadge(status),
                  ],
                ),
                if (latest.isPendingSync) ...[
                  const SizedBox(height: 6),
                  const _PendingSyncChip(),
                ],
                const SizedBox(height: 4),
                Text(
                  latest.scheduledDateLabel,
                  style: TextStyle(
                    color: context.sg.textPrimary,
                    fontWeight: FontWeight.w600,
                    fontSize: 14,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  latest.source.isNotEmpty ? latest.source : 'Transfer',
                  style: TextStyle(
                    color: context.sg.textSecondary,
                    fontWeight: FontWeight.w500,
                    fontSize: 13,
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(height: 10),
          SgCard(
            padding: const EdgeInsets.all(AppSpacing.md),
            child: Column(
              children: [
                _TimelineStop(
                  title: 'Pickup',
                  subtitle: pickup,
                  time: latest.pickupDateTimeLabel,
                  timeEmphasis: latest.isPickupOverdue,
                  color: AppColors.success,
                  isFirst: true,
                ),
                _TimelineStop(
                  title: 'Drop-off',
                  subtitle: drop,
                  time: latest.dropoffDateTimeLabel,
                  color: AppColors.error,
                  isLast: true,
                ),
              ],
            ),
          ),
          const SizedBox(height: 10),
          SgCard(
            padding: const EdgeInsets.all(AppSpacing.md),
            child: Column(
              children: [
                _InfoGridRow('Customer', latest.customerName),
                _InfoGridRow(
                  'Vehicle',
                  latest.vehicleName ?? 'Not assigned',
                ),
                _InfoGridRow(
                  'Fare',
                  'PKR ${NumberFormat('#,##0.00').format(latest.totalAmount)}',
                ),
                _InfoGridRow('Source', latest.source, isLast: true),
              ],
            ),
          ),
          const SizedBox(height: 10),
          TripMapPreviewCard(
            trip: latest,
            onTap: showNavigate && !_busy ? () => _openNavigate(latest) : null,
          ),
        ],
      ),
      bottomNavigationBar: showSticky
          ? SgStickyActionBar(
              child: _busy && primaryCta == null
                  ? const Center(
                      child: SizedBox(
                        height: 28,
                        width: 28,
                        child: CircularProgressIndicator(strokeWidth: 2.5),
                      ),
                    )
                  : Column(
                      mainAxisSize: MainAxisSize.min,
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        if (primaryCta != null) primaryCta,
                        if (showNavigate) ...[
                          if (primaryCta != null) const SizedBox(height: 8),
                          OutlinedButton.icon(
                            onPressed:
                                _busy ? null : () => _openNavigate(latest),
                            icon: const Icon(Icons.near_me_rounded),
                            label: const Text('Navigate'),
                          ),
                        ],
                        if (showReject) ...[
                          if (primaryCta != null || showNavigate)
                            const SizedBox(height: 8),
                          SgDangerOutlineButton(
                            label: 'Reject trip',
                            onPressed:
                                _busy ? null : () => _confirmReject(latest),
                          ),
                        ],
                      ],
                    ),
            )
          : null,
    );
  }
}

/// Shown instead of Accept while the driver has another trip under way.
class _ActiveTripNotice extends StatelessWidget {
  const _ActiveTripNotice({required this.active, required this.onOpen});
  final Trip active;
  final VoidCallback onOpen;

  @override
  Widget build(BuildContext context) {
    return Column(
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(
          'Finish ${active.bookingNumber} before accepting this trip.',
          textAlign: TextAlign.center,
          style: TextStyle(
            color: context.sg.textSecondary,
            fontWeight: FontWeight.w600,
          ),
        ),
        const SizedBox(height: 8),
        SgPrimaryButton(
          label: 'Open current trip',
          icon: Icons.directions_car_outlined,
          onPressed: onOpen,
        ),
      ],
    );
  }
}

/// The last step was saved on the phone and has not reached the server yet.
class _PendingSyncChip extends StatelessWidget {
  const _PendingSyncChip();

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        const Icon(Icons.cloud_upload_outlined,
            size: 16, color: AppColors.warning),
        const SizedBox(width: 6),
        Flexible(
          child: Text(
            'Saved on this phone. Waiting to sync.',
            style: TextStyle(
              color: context.sg.textSecondary,
              fontSize: 13,
              fontWeight: FontWeight.w600,
            ),
          ),
        ),
      ],
    );
  }
}

/// Confirms Complete. Returns the remarks ('' for none), or null on cancel.
class _CompleteTripDialog extends StatefulWidget {
  const _CompleteTripDialog();

  @override
  State<_CompleteTripDialog> createState() => _CompleteTripDialogState();
}

class _CompleteTripDialogState extends State<_CompleteTripDialog> {
  final _remarks = TextEditingController();

  @override
  void dispose() {
    _remarks.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Complete this trip?'),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Text(
              'Only complete it after the passenger has been dropped off.'),
          const SizedBox(height: 12),
          TextField(
            controller: _remarks,
            maxLength: 400,
            maxLines: 3,
            minLines: 1,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(
              labelText: 'Remarks (optional)',
              hintText: 'Tolls, waiting time, anything dispatch should know',
            ),
          ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        FilledButton(
          onPressed: () => Navigator.of(context).pop(_remarks.text.trim()),
          child: const Text('Complete trip'),
        ),
      ],
    );
  }
}

class _TimelineStop extends StatelessWidget {
  const _TimelineStop({
    required this.title,
    required this.subtitle,
    required this.time,
    required this.color,
    this.timeEmphasis = false,
    this.isFirst = false,
    this.isLast = false,
  });

  final String title;
  final String subtitle;
  final String time;
  final Color color;
  final bool timeEmphasis;
  final bool isFirst;
  final bool isLast;

  @override
  Widget build(BuildContext context) {
    return IntrinsicHeight(
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 24,
            child: Column(
              children: [
                if (!isFirst)
                  Expanded(
                    child: Container(width: 2, color: context.sg.divider),
                  )
                else
                  const SizedBox(height: 4),
                Container(
                  width: 12,
                  height: 12,
                  decoration: BoxDecoration(
                    color: color,
                    shape: BoxShape.circle,
                    border: Border.all(color: Colors.white, width: 2),
                    boxShadow: [
                      BoxShadow(
                        color: color.withValues(alpha: 0.35),
                        blurRadius: 4,
                      ),
                    ],
                  ),
                ),
                if (!isLast)
                  Expanded(
                    child: Container(width: 2, color: context.sg.divider),
                  )
                else
                  const SizedBox(height: 4),
              ],
            ),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Padding(
              padding: EdgeInsets.only(
                top: isFirst ? 0 : 8,
                bottom: isLast ? 0 : 8,
              ),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    title,
                    style: TextStyle(
                      fontSize: 12,
                      fontWeight: FontWeight.w600,
                      color: context.sg.textSecondary,
                    ),
                  ),
                  const SizedBox(height: 2),
                  Text(
                    subtitle,
                    style: TextStyle(
                      fontSize: 14,
                      fontWeight: FontWeight.w600,
                      color: context.sg.textPrimary,
                    ),
                  ),
                  const SizedBox(height: 2),
                  Text(
                    time,
                    style: TextStyle(
                      fontSize: 13,
                      fontWeight: FontWeight.w600,
                      color: timeEmphasis
                          ? AppColors.warning
                          : context.sg.textSecondary,
                    ),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _InfoGridRow extends StatelessWidget {
  const _InfoGridRow(this.label, this.value, {this.isLast = false});
  final String label;
  final String value;
  final bool isLast;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.only(top: 6, bottom: isLast ? 0 : 6),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 88,
            child: Text(
              label,
              style: TextStyle(
                color: context.sg.textSecondary,
                fontSize: 13,
              ),
            ),
          ),
          Expanded(
            child: Text(
              value,
              textAlign: TextAlign.right,
              style: TextStyle(
                color: context.sg.textPrimary,
                fontSize: 13,
                fontWeight: FontWeight.w600,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
