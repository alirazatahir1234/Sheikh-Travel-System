import 'package:flutter/material.dart';

import '../../../../core/l10n/l10n.dart';
import '../../../../core/l10n/owner_time.dart';
import '../../../../shared/widgets/owner_ui.dart';
import '../../../fleet/domain/fleet_display.dart';
import '../../domain/alert_display.dart';
import '../../domain/owner_inbox.dart';

/// The one helpful thing to do about a card.
enum InboxAction {
  call,
  vehicle,
  silentVehicles,
  service,
  papers,
  security,
  none,
}

/// How a card reads: plain words, an icon, a colour and the main button.
/// Home and Alerts both use it, so the same thing is always said the same way.
class InboxWords {
  const InboxWords({
    required this.title,
    required this.sub,
    required this.icon,
    required this.tone,
    required this.action,
    this.actionLabel = '',
  });

  final String title;
  final String sub;
  final IconData icon;
  final OwnerTone tone;
  final InboxAction action;

  /// Empty when [action] is [InboxAction.none].
  final String actionLabel;

  factory InboxWords.of(AppLocalizations l10n, InboxCard c, {DateTime? now}) {
    final clock = now ?? DateTime.now();
    final ago = agoText(l10n, c.time, now: clock);
    final place = cleanAddressLine(c.place);
    final plate = joinParts(l10n, [c.plate, c.company]);
    final about = joinParts(l10n, [plate, c.driverName, ago]);
    final many = c.count;

    final (InboxAction, String) call = c.driverPhone != null
        ? (
            InboxAction.call,
            c.driverName == null
                ? l10n.owCallDriver
                : l10n.owCallName(c.driverName!),
          )
        : c.vehicleId != null
            ? (InboxAction.vehicle, l10n.owSeeVehicle)
            : (InboxAction.none, '');
    final (InboxAction, String) see = c.vehicleId != null
        ? (InboxAction.vehicle, l10n.owSeeVehicle)
        : (InboxAction.none, '');

    InboxWords words(
      String title,
      String sub,
      IconData icon,
      OwnerTone tone, [
      (InboxAction, String) act = (InboxAction.none, ''),
    ]) =>
        InboxWords(
          title: title,
          sub: sub,
          icon: icon,
          tone: tone,
          action: act.$1,
          actionLabel: act.$2,
        );
    String times(String title) =>
        many == 1 ? title : l10n.owTitleTimes(many, setApart(l10n, title));

    switch (c.kind) {
      case InboxKind.sos:
        return words(
          c.driverName == null
              ? l10n.owSosButton
              : l10n.owPressedSos(setApart(l10n, c.driverName!)),
          joinParts(l10n, [plate, place, ago]),
          Icons.sos_rounded,
          OwnerTone.hot,
          call,
        );
      case InboxKind.theft:
        return words(
          l10n.owPossibleTheft,
          about,
          Icons.shield_outlined,
          OwnerTone.danger,
          (InboxAction.security, l10n.owOpenSecurity),
        );
      case InboxKind.powerCut:
        return words(
          l10n.owPowerCut,
          about,
          Icons.power_off_outlined,
          OwnerTone.danger,
          see,
        );
      case InboxKind.tow:
        return words(
          l10n.owTow,
          about,
          Icons.car_crash_outlined,
          OwnerTone.danger,
          see,
        );
      case InboxKind.tamper:
        return words(
          l10n.owTamper,
          about,
          Icons.gpp_maybe_outlined,
          OwnerTone.danger,
          see,
        );
      case InboxKind.urgent:
        return words(
          times(l10n.owUrgentAlert),
          joinParts(l10n, [_typeName(l10n, c.type ?? ''), about]),
          Icons.warning_amber_rounded,
          OwnerTone.danger,
          see,
        );
      case InboxKind.noSignal:
        if (c.vehicleIds.length > 1) {
          return words(
            l10n.owVehiclesNoSignal(c.count),
            '',
            Icons.signal_wifi_off_rounded,
            OwnerTone.danger,
            (InboxAction.silentVehicles, l10n.owSeeList),
          );
        }
        return words(
          c.time == null
              ? l10n.owNoSignal
              : l10n.owNoSignalFor(spanText(l10n, clock.difference(c.time!))),
          joinParts(
            l10n,
            [
              plate,
              if (place != null) l10n.owLastSeenAt(setApart(l10n, place))
            ],
          ),
          Icons.signal_wifi_off_rounded,
          OwnerTone.danger,
          see,
        );
      case InboxKind.tooFast:
        return words(
          times(
            c.speed == null
                ? l10n.owTooFastPlain
                : l10n.owTooFast(c.speed!.round().toString()),
          ),
          joinParts(l10n, [
            about,
            if (c.limit != null) l10n.owLimit(c.limit!.round().toString()),
          ]),
          Icons.speed_rounded,
          OwnerTone.warn,
          call,
        );
      case InboxKind.hardBraking:
        return words(
          times(l10n.owHardBraking),
          about,
          Icons.warning_amber_rounded,
          OwnerTone.warn,
          call,
        );
      case InboxKind.hardAcceleration:
        return words(
          times(l10n.owHardAcceleration),
          about,
          Icons.warning_amber_rounded,
          OwnerTone.warn,
          call,
        );
      case InboxKind.leftZone:
        return words(
          times(
            c.zone == null
                ? l10n.owLeftZonePlain
                : l10n.owLeftZone(setApart(l10n, c.zone!)),
          ),
          about,
          Icons.fence_outlined,
          c.done == InboxDone.resolve ? OwnerTone.danger : OwnerTone.warn,
          see,
        );
      case InboxKind.zone:
        final title = switch (c.type) {
          'geofence_not_arrived' => l10n.owNotArrived,
          'geofence_dwell' => l10n.owStayedTooLong,
          'geofence_idle' => l10n.owEngineOnInZone,
          _ => l10n.owZoneAlert,
        };
        return words(
          times(title),
          joinParts(l10n, [c.zone, about]),
          Icons.fence_outlined,
          c.done == InboxDone.resolve ? OwnerTone.danger : OwnerTone.warn,
          see,
        );
      case InboxKind.lowBattery:
        return words(
          l10n.owLowBattery,
          joinParts(l10n, [plate, ago]),
          Icons.battery_alert_rounded,
          OwnerTone.warn,
          see,
        );
      case InboxKind.vehicleAlert:
        return words(
          times(l10n.owVehicleAlert),
          joinParts(l10n, [_typeName(l10n, c.type ?? ''), about]),
          Icons.notifications_active_outlined,
          OwnerTone.warn,
          see,
        );
      case InboxKind.service:
        final late = c.dueDate == null
            ? null
            : l10n.owDaysLate(-daysUntil(c.dueDate!, now: clock));
        return words(
          many == 1 ? l10n.owServiceLate : l10n.owServicesLate(many),
          joinParts(l10n, [plate, late]),
          Icons.build_outlined,
          OwnerTone.warn,
          (InboxAction.service, l10n.owSeeService),
        );
      case InboxKind.papers:
        return words(
          c.ended > 0
              ? l10n.owPapersEnded(c.ended)
              : l10n.owPapersEndSoon(c.endingSoon),
          c.ended > 0 && c.endingSoon > 0
              ? l10n.owPapersEndSoon(c.endingSoon)
              : '',
          Icons.description_outlined,
          c.ended > 0 ? OwnerTone.danger : OwnerTone.warn,
          (InboxAction.papers, l10n.owSeePapers),
        );
      case InboxKind.engine:
        return words(
          l10n.owEngineTimes(many),
          joinParts(l10n, [plate, ago]),
          Icons.power_settings_new_rounded,
          OwnerTone.quiet,
          see,
        );
    }
  }
}

/// "service, papers" for "Could not check: …".
String inboxSourceNames(AppLocalizations l10n, Set<InboxSource> sources) =>
    joinParts(l10n, [
      for (final s in InboxSource.values)
        if (sources.contains(s))
          switch (s) {
            InboxSource.sos => l10n.owSourceSos,
            InboxSource.alerts => l10n.owSourceAlerts,
            InboxSource.security => l10n.owSourceSecurity,
            InboxSource.vehicles => l10n.owSourceVehicles,
            InboxSource.service => l10n.owSourceService,
            InboxSource.papers => l10n.owSourcePapers,
          },
    ]);

/// What a general "vehicle alert" is about. The older names are English only,
/// so elsewhere a type without its own words is left out.
String? _typeName(AppLocalizations l10n, String type) => switch (type) {
      'alarm' => l10n.owTypeTrackerAlarm,
      'fuel_theft' || 'fuel_fraud' => l10n.owTypeFuel,
      'engine_fault' => l10n.owTypeEngineFault,
      'idle_vehicle' => l10n.owTypeIdling,
      'maintenance_due' => l10n.owTypeService,
      _ => l10n.localeName.startsWith('en') ? alertTypeMeta(type).title : null,
    };
