import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/l10n/l10n.dart';
import '../../../../core/l10n/owner_time.dart';
import '../../../../shared/widgets/owner_ui.dart';
import '../../../alerts/domain/owner_inbox.dart';
import '../../../alerts/presentation/owner_inbox_notifier.dart';
import '../../../auth/data/auth_repository.dart';
import '../../../auth/data/session_scope.dart';
import '../../../auth/domain/auth_models.dart';
import '../../../maintenance/data/maintenance_api.dart';
import '../../../maintenance/domain/maintenance_models.dart';
import '../../domain/fleet_models.dart';
import '../../domain/fleet_status.dart';
import '../vehicle_commands_sheet.dart';
import '../widgets/fleet_status_chip.dart';

/// Service plans of one vehicle. Needs Maintenance.View.
final vehicleServicePlansProvider = FutureProvider.autoDispose
    .family<List<MaintenanceScheduleItem>, int>((ref, id) async {
  if (ref.keepAliveForSessionFor(kDetailCacheTtl) == null) {
    throw StateError('Not signed in');
  }
  final plans =
      await ref.read(maintenanceApiProvider).listSchedules(vehicleId: id);
  return [
    for (final p in plans)
      if (p.vehicleId == id && p.isActive) p,
  ];
});

/// "On", "Off, last known" or "Not reported".
String engineText(
  AppLocalizations l10n,
  FleetVehicleLocation v, {
  DateTime? now,
}) {
  final on = v.ignition;
  // Engine wire says off, speed says driving: the wire is not to be trusted.
  if (on == null || (!on && v.speed >= movingThresholdKmh)) {
    return l10n.owNotReported;
  }
  return _asOf(l10n, on ? l10n.owOn : l10n.owOff, v, now);
}

/// "87%", or "87%, last known". Null when the tracker sends no battery.
String? batteryText(
  AppLocalizations l10n,
  FleetVehicleLocation v, {
  DateTime? now,
}) {
  final level = v.batteryLevel;
  return level == null ? null : _asOf(l10n, '${level.round()}%', v, now);
}

String _asOf(
  AppLocalizations l10n,
  String value,
  FleetVehicleLocation v,
  DateTime? now,
) {
  final live = FleetLiveSnapshot.fromLocation(v, now: now);
  return live.isLive && !live.isStale ? value : l10n.owLastKnown(value);
}

/// Date of the next service, or the one that was missed. Dates only: the
/// server's late kilometres are always 0. [recorded] comes from the vehicle's
/// last service record; once passed it may be long done, so it is not used.
DateTime? nextServiceDate({
  Iterable<DateTime?> planned = const [],
  DateTime? recorded,
  DateTime? now,
}) {
  final dates = [
    ...planned.nonNulls,
    if (recorded != null && daysUntil(recorded, now: now) >= 0) recorded,
  ]..sort();
  return dates.firstOrNull;
}

/// Card with what an owner asks about one vehicle: engine, battery, service,
/// papers, alerts. A row is only there when it can answer or be opened.
class VehicleFacts extends ConsumerWidget {
  const VehicleFacts({
    super.key,
    required this.vehicle,
    required this.detail,
    required this.oneCompany,
    required this.now,
  });

  final FleetVehicleLocation vehicle;
  final VehicleDetail? detail;

  /// False while a platform admin looks at all companies together: service,
  /// papers and alerts then belong to the admin's own company, not this one.
  final bool oneCompany;
  final DateTime now;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = context.l10n;
    final id = vehicle.vehicleId;
    final session = ref.watch(fleetSessionProvider);
    bool can(String permission) =>
        oneCompany && (session?.hasPermission(permission) ?? false);
    void open(String to) => unawaited(context.push(to));

    final facts = <({
      String title,
      String? value,
      OwnerTone? tone,
      VoidCallback? onTap,
    })>[];
    void add(
      String title,
      String? value, {
      OwnerTone? tone,
      VoidCallback? onTap,
    }) =>
        facts.add((title: title, value: value, tone: tone, onTap: onTap));

    add(l10n.owEngine, engineText(l10n, vehicle, now: now));
    final battery = batteryText(l10n, vehicle, now: now);
    if (battery != null) add(l10n.owTrackerBattery, battery);

    final inbox = ref.watch(ownerInboxProvider);
    final cards = [
      for (final c in inbox.cards)
        if (c.vehicleIds.contains(id)) c,
    ];

    if (can(FleetPermissions.maintenanceView)) {
      final plans = ref.watch(vehicleServicePlansProvider(id));
      final (text, tone) = _service(l10n, plans, cards);
      add(
        l10n.owNextService,
        text,
        tone: tone,
        onTap: () => open('/fleet/maintenance'),
      );
    } else if (nextServiceDate(recorded: detail?.nextServiceDue, now: now)
        case final date?) {
      final (text, tone) = _due(l10n, date);
      add(l10n.owNextService, text, tone: tone);
    }

    // No claim about this vehicle's papers: the server names the vehicle on a
    // paper only by a name that two vehicles can share.
    if (can(FleetPermissions.vehicleView)) {
      add(
        l10n.owPapers,
        l10n.owOpen,
        tone: OwnerTone.good,
        onTap: () => open('/documents'),
      );
    }

    if (can(FleetPermissions.gpsView)) {
      final (text, tone) = _alerts(
        l10n,
        inbox,
        cards.length,
        known: can(FleetPermissions.gpsAlertView),
      );
      add(
        l10n.alerts,
        text,
        tone: tone,
        onTap: () => open('/alerts?vehicleId=$id'),
      );
    }

    if (session?.canUseGpsCommands ?? false) {
      add(
        l10n.owLockStopEngine,
        l10n.owOpen,
        tone: OwnerTone.good,
        onTap: () => unawaited(showVehicleCommandsSheet(context, id)),
      );
    }
    if (can(FleetPermissions.vehicleView)) {
      add(
        l10n.owMoreDetails,
        l10n.owOpen,
        tone: OwnerTone.good,
        onTap: () => open('/fleet/vehicles/$id/details'),
      );
    }

    return OwnerSection(
      children: [
        for (final (i, f) in facts.indexed)
          OwnerRow(
            title: f.title,
            value: f.value,
            valueTone: f.tone,
            onTap: f.onTap,
            last: i == facts.length - 1,
          ),
      ],
    );
  }

  (String?, OwnerTone?) _service(
    AppLocalizations l10n,
    AsyncValue<List<MaintenanceScheduleItem>> plans,
    List<InboxCard> cards,
  ) {
    final rows = plans.valueOrNull;
    if (rows == null) {
      return plans.hasError
          ? (l10n.owCouldNotLoad, OwnerTone.warn)
          : (null, null);
    }
    final recorded = detail?.nextServiceDue;
    final date = nextServiceDate(
      planned: [
        for (final p in rows) p.dueDate,
        // Open work orders have a date too; the to-do list knows the late ones.
        for (final c in cards)
          if (c.kind == InboxKind.service) c.dueDate,
      ],
      recorded: recorded,
      now: now,
    );
    if (date != null) return _due(l10n, date);
    // Planned by kilometres only, or an old date, or the record is not here:
    // no date to show, but "Not set" would be a guess.
    return rows.isEmpty && detail != null && recorded == null
        ? (l10n.owNotSet, null)
        : (l10n.owOpen, OwnerTone.good);
  }

  (String, OwnerTone?) _due(AppLocalizations l10n, DateTime date) {
    final days = daysUntil(date, now: now);
    return switch (days) {
      < 0 => (l10n.owDaysLate(-days), OwnerTone.warn),
      0 => (l10n.owDueToday, OwnerTone.warn),
      _ => (l10n.owInDays(days), null),
    };
  }

  (String?, OwnerTone?) _alerts(
    AppLocalizations l10n,
    OwnerInboxState inbox,
    int count, {
    required bool known,
  }) {
    if (count > 0) {
      return (
        l10n.owToDoCount(inbox.more ? '$count+' : '$count'),
        OwnerTone.warn,
      );
    }
    if (inbox.loading) return (null, null);
    if (!known || inbox.more) return (l10n.owOpen, OwnerTone.good);
    return inbox.failed.every((s) => s == InboxSource.papers)
        ? (l10n.owNothingToDo, null)
        : (l10n.owCouldNotLoad, OwnerTone.warn);
  }
}
