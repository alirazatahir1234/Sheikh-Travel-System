import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../../core/constants/app_theme.dart';
import '../../../../features/auth/data/auth_repository.dart';
import '../../../../features/auth/domain/auth_models.dart';
import '../../../../shared/widgets/sg_ui.dart';
import '../../data/fleet_api.dart';
import '../../domain/fleet_models.dart';
import '../../domain/history_range.dart';
import '../../domain/trip_display.dart';
import '../playback/playback_helpers.dart';
import '../../../../core/time/tenant_time.dart';
import '../../../../core/errors/error_handler.dart';
import '../../../../core/l10n/l10n.dart';

enum PlaybackRangePreset {
  hours6,
  today,
  yesterday,
  days3,
  days7,
  custom,
}

extension on PlaybackRangePreset {
  String get label => switch (this) {
        PlaybackRangePreset.hours6 => L10n.current.last6h,
        PlaybackRangePreset.today => L10n.current.today2,
        PlaybackRangePreset.yesterday => L10n.current.yesterday,
        PlaybackRangePreset.days3 => L10n.current.last3Days,
        PlaybackRangePreset.days7 => L10n.current.last7Days,
        PlaybackRangePreset.custom => L10n.current.custom,
      };

  String get queryValue => switch (this) {
        PlaybackRangePreset.hours6 => 'hours6',
        PlaybackRangePreset.today => 'today',
        PlaybackRangePreset.yesterday => 'yesterday',
        PlaybackRangePreset.days3 => 'days3',
        PlaybackRangePreset.days7 => 'days7',
        PlaybackRangePreset.custom => 'custom',
      };
}

/// Vehicle detail → Playback tab: history summary + trip list before full player.
class VehiclePlaybackTab extends ConsumerStatefulWidget {
  const VehiclePlaybackTab({super.key, required this.vehicleId});

  final int vehicleId;

  @override
  ConsumerState<VehiclePlaybackTab> createState() => _VehiclePlaybackTabState();
}

class _VehiclePlaybackTabState extends ConsumerState<VehiclePlaybackTab> {
  static const _quickPresets = [
    PlaybackRangePreset.hours6,
    PlaybackRangePreset.today,
    PlaybackRangePreset.yesterday,
    PlaybackRangePreset.days3,
    PlaybackRangePreset.days7,
  ];

  PlaybackRangePreset _preset = PlaybackRangePreset.today;
  late DateTime _from;
  late DateTime _to;

  bool _loading = true;
  String? _error;
  List<GpsTrip> _trips = const [];

  final _dayFmt = DateFormat('dd MMM yyyy');
  final _rangeFmt = DateFormat('dd MMM yyyy, h:mm a');
  final _lastActFmt = DateFormat('dd MMM yyyy • h:mm a');
  final _timeFmt = DateFormat('h:mm a');

  @override
  void initState() {
    super.initState();
    _applyPreset(PlaybackRangePreset.today, reload: false);
    unawaited(_load());
  }

  void _applyPreset(PlaybackRangePreset preset, {bool reload = true}) {
    final now = DateTime.now();
    late DateTime from;
    late DateTime to;
    switch (preset) {
      case PlaybackRangePreset.hours6:
        (from, to) = historyRangeUtc(HistoryRange.hours6, now: now);
      case PlaybackRangePreset.today:
        (from, to) = historyRangeUtc(HistoryRange.today, now: now);
      case PlaybackRangePreset.yesterday:
        (from, to) = historyRangeUtc(HistoryRange.yesterday, now: now);
      case PlaybackRangePreset.days3:
        (from, to) = historyRangeUtc(HistoryRange.days3, now: now);
      case PlaybackRangePreset.days7:
        (from, to) = historyRangeUtc(HistoryRange.days7, now: now);
      case PlaybackRangePreset.custom:
        from = _from;
        to = _to;
    }
    setState(() {
      _preset = preset;
      _from = from;
      _to = to;
    });
    if (reload) unawaited(_load());
  }

  Future<void> _load() async {
    if (!mounted) return;
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final trips = await ref.read(fleetApiProvider).getGpsTrips(
            vehicleId: widget.vehicleId,
            from: _from.toUtc(),
            to: _to.toUtc(),
            pageSize: 100,
          );
      if (!mounted) return;
      trips.sort((a, b) => b.startTime.compareTo(a.startTime));
      setState(() {
        _trips = trips;
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _loading = false;
        _error = ErrorHandler.message(e);
        _trips = const [];
      });
    }
  }

  Future<void> _pickCustomRange() async {
    // Pickers show and return wall-clock time in the company zone.
    final now = TenantTime.inZone(DateTime.now());
    final fromDate = await showDatePicker(
      context: context,
      initialDate: TenantTime.inZone(_from),
      firstDate: now.subtract(const Duration(days: 365)),
      lastDate: now,
      helpText: context.l10n.fromDate,
    );
    if (fromDate == null || !mounted) return;
    final fromTime = await showTimePicker(
      context: context,
      initialTime: TimeOfDay.fromDateTime(TenantTime.inZone(_from)),
      helpText: context.l10n.fromTime,
    );
    if (!mounted) return;
    final from = TenantTime.fromWallTime(
      fromDate.year,
      fromDate.month,
      fromDate.day,
      hour: fromTime?.hour ?? 0,
      minute: fromTime?.minute ?? 0,
    );
    final toDate = await showDatePicker(
      context: context,
      initialDate: TenantTime.inZone(_to.isAfter(from) ? _to : from),
      firstDate: TenantTime.inZone(from),
      lastDate: now,
      helpText: context.l10n.toDate,
    );
    if (toDate == null || !mounted) return;
    final toTime = await showTimePicker(
      context: context,
      initialTime: TimeOfDay.fromDateTime(TenantTime.inZone(_to)),
      helpText: context.l10n.toTime,
    );
    if (!mounted) return;
    var to = TenantTime.fromWallTime(
      toDate.year,
      toDate.month,
      toDate.day,
      hour: toTime?.hour ?? 23,
      minute: toTime?.minute ?? 59,
    );
    if (!to.isAfter(from)) {
      to = from.add(const Duration(hours: 1));
    }
    setState(() {
      _preset = PlaybackRangePreset.custom;
      _from = from;
      _to = to;
    });
    await _load();
  }

  String get _periodTitle => switch (_preset) {
        PlaybackRangePreset.hours6 => context.l10n.last6Hours,
        PlaybackRangePreset.today => context.l10n.today2,
        PlaybackRangePreset.yesterday => context.l10n.yesterday,
        PlaybackRangePreset.days3 => context.l10n.last3Days,
        PlaybackRangePreset.days7 => context.l10n.last7Days,
        PlaybackRangePreset.custom =>
          '${_dayFmt.format(TenantTime.inZone(_from))} – ${_dayFmt.format(TenantTime.inZone(_to))}',
      };

  void _openHistory({String? tripKey, bool playFull = false}) {
    final params = <String, String>{};
    if (tripKey != null && tripKey.isNotEmpty) {
      params['tripKey'] = tripKey;
    } else {
      params['preset'] = _preset.queryValue;
      if (_preset == PlaybackRangePreset.custom) {
        params['from'] = _from.toUtc().toIso8601String();
        params['to'] = _to.toUtc().toIso8601String();
      }
      if (playFull) params['play'] = 'full';
    }
    // Explicit history path (sibling of vehicle detail) — never /fleet/map.
    unawaited(context.push(
      Uri(
        path: '/fleet/vehicles/${widget.vehicleId}/history',
        queryParameters: params.isEmpty ? null : params,
      ).toString(),
    ));
  }

  void _openTrip(GpsTrip trip) {
    final key = trip.tripKey?.trim();
    if (key != null && key.isNotEmpty) {
      _openHistory(tripKey: key);
      return;
    }
    // No trip key — open range playback scoped to trip window via custom range.
    unawaited(context.push(
      Uri(
        path: '/fleet/vehicles/${widget.vehicleId}/history',
        queryParameters: {
          'preset': 'custom',
          'from': trip.startTime.toUtc().toIso8601String(),
          'to': trip.endTime.toUtc().toIso8601String(),
          'play': 'full',
        },
      ).toString(),
    ));
  }

  @override
  Widget build(BuildContext context) {
    final canView = ref.watch(fleetSessionProvider)?.hasPermission(
              FleetPermissions.gpsView,
            ) ??
        false;
    if (!canView) {
      return SgEmptyState(
        icon: Icons.lock_outline_rounded,
        title: context.l10n.gpsAccessRequired,
        subtitle: context.l10n.youDoNotHavePermissionTo2,
      );
    }

    final moving = filterTrips(_trips, TripListFilter.moving);
    final stops = filterTrips(_trips, TripListFilter.stops);
    final totalKm = moving.fold<double>(0, (s, t) => s + t.distanceKm);
    final driveMinutes = moving.fold<int>(0, (s, t) => s + t.durationMinutes);
    final maxSpeed = moving.isEmpty
        ? 0.0
        : moving.map(displayMaxSpeedKmh).reduce((a, b) => a > b ? a : b);
    final lastTrip = _trips.isEmpty ? null : _trips.first;
    final recentMoving = moving.take(8).toList();
    final hasData = _trips.isNotEmpty;

    return RefreshIndicator(
      onRefresh: _load,
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 12, 16, 28),
        children: [
          Text(
            context.l10n.playbackHistory,
            style: const TextStyle(
              fontSize: 18,
              fontWeight: FontWeight.w800,
            ),
          ),
          const SizedBox(height: 4),
          Text(
            context.l10n.selectPeriodReviewTripsThenOpen,
            style: TextStyle(
              color: context.sg.textSecondary,
              height: 1.35,
              fontSize: 13,
            ),
          ),
          const SizedBox(height: 16),
          Text(
            context.l10n.selectPeriod,
            style: TextStyle(
              fontWeight: FontWeight.w700,
              fontSize: 13,
              color: context.sg.textSecondary,
            ),
          ),
          const SizedBox(height: 10),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              for (final p in _quickPresets)
                _RangeChip(
                  label: p.label,
                  selected: _preset == p,
                  onTap: () => _applyPreset(p),
                ),
            ],
          ),
          const SizedBox(height: 12),
          _CustomRangeCard(
            label: _preset == PlaybackRangePreset.custom
                ? '${_rangeFmt.format(TenantTime.inZone(_from))} → ${_rangeFmt.format(TenantTime.inZone(_to))}'
                : context.l10n.pickCustomDateTime,
            selected: _preset == PlaybackRangePreset.custom,
            onTap: _pickCustomRange,
          ),
          const SizedBox(height: 20),
          if (_loading)
            const Padding(
              padding: EdgeInsets.symmetric(vertical: 48),
              child: Center(child: SgBrandLoader()),
            )
          else if (_error != null)
            _ErrorBlock(message: _error!, onRetry: _load)
          else if (!hasData)
            _EmptyGpsBlock(onChangeRange: _pickCustomRange)
          else ...[
            _SummaryCard(
              periodTitle: _periodTitle,
              tripCount: moving.length,
              stopCount: stops.length,
              distanceKm: totalKm,
              driveMinutes: driveMinutes,
              maxSpeedKmh: maxSpeed,
              lastActivity: lastTrip == null
                  ? null
                  : (
                      when: _lastActFmt
                          .format(TenantTime.inZone(lastTrip.endTime)),
                      place: formatTripRoute(lastTrip).primary,
                      distanceKm: lastTrip.distanceKm,
                      minutes: lastTrip.durationMinutes,
                    ),
            ),
            const SizedBox(height: 20),
            Row(
              children: [
                Expanded(
                  child: Text(
                    context.l10n.recentTrips,
                    style: const TextStyle(
                      fontSize: 16,
                      fontWeight: FontWeight.w800,
                    ),
                  ),
                ),
                TextButton(
                  onPressed: () => _openHistory(),
                  child: Text(context.l10n.viewAll),
                ),
              ],
            ),
            if (recentMoving.isEmpty)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 12),
                child: Text(
                  stops.isNotEmpty
                      ? context.l10n.onlyStopsInThisPeriodOpen
                      : context.l10n.noMotionTripsInThisPeriod,
                  style: TextStyle(color: context.sg.textSecondary),
                ),
              )
            else
              for (final trip in recentMoving) ...[
                _PlaybackTripCard(
                  trip: trip,
                  timeFmt: _timeFmt,
                  dayFmt: _dayFmt,
                  onTap: () => _openTrip(trip),
                ),
                const SizedBox(height: 8),
              ],
            const SizedBox(height: 12),
            FilledButton.icon(
              onPressed: () => _openHistory(playFull: true),
              icon: const Icon(Icons.play_arrow_rounded),
              label: Text(context.l10n.viewPlayback),
              style: FilledButton.styleFrom(
                minimumSize: const Size.fromHeight(48),
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class _RangeChip extends StatelessWidget {
  const _RangeChip({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Material(
      color: selected ? AppColors.primary : Colors.white,
      borderRadius: BorderRadius.circular(20),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(20),
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 9),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(20),
            border: Border.all(
              color: selected ? AppColors.primary : context.sg.textSecondary,
              width: selected ? 1.5 : 1.2,
            ),
          ),
          child: Text(
            label,
            style: TextStyle(
              fontWeight: FontWeight.w700,
              fontSize: 13,
              color: selected ? Colors.white : context.sg.textPrimary,
            ),
          ),
        ),
      ),
    );
  }
}

class _CustomRangeCard extends StatelessWidget {
  const _CustomRangeCard({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Material(
      color: selected
          ? AppColors.primary.withValues(alpha: 0.08)
          : context.sg.card,
      borderRadius: BorderRadius.circular(12),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(12),
        child: Container(
          width: double.infinity,
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 14),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(12),
            border: Border.all(
              color: selected ? AppColors.primary : context.sg.border,
              width: selected ? 1.5 : 1,
            ),
          ),
          child: Row(
            children: [
              Icon(
                Icons.calendar_month_rounded,
                color: selected ? AppColors.primary : context.sg.textSecondary,
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      context.l10n.customDateTime,
                      style: TextStyle(
                        fontWeight: FontWeight.w800,
                        fontSize: 14,
                        color: selected
                            ? AppColors.primary
                            : context.sg.textPrimary,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      label,
                      style: TextStyle(
                        fontSize: 12,
                        color: context.sg.textSecondary,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ],
                ),
              ),
              Icon(Icons.chevron_right_rounded, color: context.sg.textMuted),
            ],
          ),
        ),
      ),
    );
  }
}

class _SummaryCard extends StatelessWidget {
  const _SummaryCard({
    required this.periodTitle,
    required this.tripCount,
    required this.stopCount,
    required this.distanceKm,
    required this.driveMinutes,
    required this.maxSpeedKmh,
    this.lastActivity,
  });

  final String periodTitle;
  final int tripCount;
  final int stopCount;
  final double distanceKm;
  final int driveMinutes;
  final double maxSpeedKmh;
  final ({
    String when,
    String place,
    double distanceKm,
    int minutes,
  })? lastActivity;

  @override
  Widget build(BuildContext context) {
    return SgCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            periodTitle,
            style: const TextStyle(
              fontWeight: FontWeight.w800,
              fontSize: 15,
            ),
          ),
          const SizedBox(height: 10),
          Text(
            context.l10n.available2(tripCount,
                tripCount == 1 ? context.l10n.trip : context.l10n.trips2),
            style: const TextStyle(
              fontWeight: FontWeight.w700,
              color: AppColors.primary,
            ),
          ),
          const SizedBox(height: 6),
          Text(
            context.l10n.kmTravelledDriving(distanceKm.toStringAsFixed(1),
                formatDurationMinutes(driveMinutes)),
            style: TextStyle(
              fontSize: 13,
              color: context.sg.textSecondary,
              fontWeight: FontWeight.w600,
            ),
          ),
          const SizedBox(height: 8),
          Wrap(
            spacing: 12,
            runSpacing: 4,
            children: [
              _metaDot(
                context,
                '$stopCount ${stopCount == 1 ? 'stop' : 'stops'}',
              ),
              if (maxSpeedKmh > 0)
                _metaDot(
                  context,
                  context.l10n.maxKmH2(maxSpeedKmh.toStringAsFixed(0)),
                ),
            ],
          ),
          if (lastActivity != null) ...[
            const SizedBox(height: 14),
            const Divider(height: 1),
            const SizedBox(height: 12),
            Text(
              context.l10n.lastActivity,
              style: TextStyle(
                fontSize: 12,
                fontWeight: FontWeight.w700,
                color: context.sg.textMuted,
              ),
            ),
            const SizedBox(height: 4),
            Text(
              lastActivity!.when,
              style: const TextStyle(fontWeight: FontWeight.w700),
            ),
            const SizedBox(height: 2),
            Text(
              lastActivity!.place,
              maxLines: 2,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(
                fontSize: 13,
                color: context.sg.textSecondary,
              ),
            ),
            const SizedBox(height: 2),
            Text(
              context.l10n.km(lastActivity!.distanceKm.toStringAsFixed(1),
                  formatDurationMinutesCompact(lastActivity!.minutes)),
              style: TextStyle(
                fontSize: 12,
                color: context.sg.textMuted,
                fontWeight: FontWeight.w600,
              ),
            ),
          ],
        ],
      ),
    );
  }

  Widget _metaDot(BuildContext context, String text) {
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Container(
          width: 6,
          height: 6,
          decoration: const BoxDecoration(
            color: AppColors.primary,
            shape: BoxShape.circle,
          ),
        ),
        const SizedBox(width: 6),
        Text(
          text,
          style: TextStyle(
            fontSize: 12,
            fontWeight: FontWeight.w600,
            color: context.sg.textSecondary,
          ),
        ),
      ],
    );
  }
}

class _PlaybackTripCard extends StatelessWidget {
  const _PlaybackTripCard({
    required this.trip,
    required this.timeFmt,
    required this.dayFmt,
    required this.onTap,
  });

  final GpsTrip trip;
  final DateFormat timeFmt;
  final DateFormat dayFmt;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final start = TenantTime.inZone(trip.startTime);
    final end = TenantTime.inZone(trip.endTime);
    final sameDay = start.year == end.year &&
        start.month == end.month &&
        start.day == end.day;
    final timeLabel = sameDay
        ? '${timeFmt.format(start)} → ${timeFmt.format(end)}'
        : '${dayFmt.format(start)} ${timeFmt.format(start)} → '
            '${dayFmt.format(end)} ${timeFmt.format(end)}';
    final route = formatTripRoute(trip);

    return SgCard(
      onTap: onTap,
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Icon(
            Icons.directions_car_filled_rounded,
            color: AppColors.primary,
            size: 22,
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  timeLabel,
                  style: const TextStyle(
                    fontWeight: FontWeight.w800,
                    fontSize: 14,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  route.primary,
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    fontSize: 13,
                    color: context.sg.textSecondary,
                    fontWeight: FontWeight.w600,
                  ),
                ),
                const SizedBox(height: 6),
                Text(
                  context.l10n.kmAvg(
                      trip.distanceKm.toStringAsFixed(1),
                      formatDurationMinutesCompact(trip.durationMinutes),
                      formatTripAvgSpeed(trip)),
                  style: TextStyle(
                    fontSize: 12,
                    color: context.sg.textMuted,
                    fontWeight: FontWeight.w600,
                  ),
                ),
              ],
            ),
          ),
          Icon(Icons.chevron_right_rounded, color: context.sg.textMuted),
        ],
      ),
    );
  }
}

class _EmptyGpsBlock extends StatelessWidget {
  const _EmptyGpsBlock({required this.onChangeRange});

  final VoidCallback onChangeRange;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 36, horizontal: 8),
      child: Column(
        children: [
          Container(
            width: 64,
            height: 64,
            decoration: BoxDecoration(
              color: AppColors.primary.withValues(alpha: 0.1),
              shape: BoxShape.circle,
            ),
            child: const Icon(
              Icons.location_off_outlined,
              size: 32,
              color: AppColors.primary,
            ),
          ),
          const SizedBox(height: 16),
          Text(
            context.l10n.noGpsHistory,
            style: const TextStyle(
              fontSize: 17,
              fontWeight: FontWeight.w800,
            ),
          ),
          const SizedBox(height: 8),
          Text(
            context.l10n.noGpsPositionsWereRecordedFor,
            textAlign: TextAlign.center,
            style: TextStyle(
              color: context.sg.textSecondary,
              height: 1.4,
              fontSize: 13,
            ),
          ),
          const SizedBox(height: 20),
          OutlinedButton(
            onPressed: onChangeRange,
            child: Text(context.l10n.changeDateRange),
          ),
        ],
      ),
    );
  }
}

class _ErrorBlock extends StatelessWidget {
  const _ErrorBlock({required this.message, required this.onRetry});

  final String message;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 32),
      child: Column(
        children: [
          Text(
            context.l10n.couldNotLoadPlaybackHistory,
            style: const TextStyle(fontWeight: FontWeight.w800),
          ),
          const SizedBox(height: 8),
          Text(
            message,
            textAlign: TextAlign.center,
            style: TextStyle(
              color: context.sg.textSecondary,
              fontSize: 12,
            ),
          ),
          const SizedBox(height: 12),
          OutlinedButton(onPressed: onRetry, child: Text(context.l10n.retry)),
        ],
      ),
    );
  }
}
