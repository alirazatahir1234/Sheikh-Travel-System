import 'package:flutter/material.dart';

import '../../../core/l10n/l10n.dart';
import '../../../core/navigation/fleet_nav_config.dart';
import '../../auth/domain/auth_models.dart';

/// One screen the owner menu can open.
class OwnerMenuLink {
  const OwnerMenuLink(this.route, this.title, this.icon, {this.sub});

  final String route;
  final String title;
  final IconData icon;
  final String? sub;
}

/// One row of the menu. With more than one link it asks which one to open.
class OwnerMenuRow {
  const OwnerMenuRow(this.title, this.icon, this.links);

  OwnerMenuRow.one(OwnerMenuLink link) : this(link.title, link.icon, [link]);

  final String title;
  final IconData icon;
  final List<OwnerMenuLink> links;
}

class OwnerMenuGroup {
  const OwnerMenuGroup(this.title, this.rows);

  final String title;
  final List<OwnerMenuRow> rows;
}

/// Same rule as the older menu, so a screen never shows in one and not in the
/// other. Recent activity was only on the old Home and has no rule of its own.
bool ownerCanOpen(FleetSession session, String route) {
  for (final e in [
    ...FleetNavConfig.ownerMoreEntries,
    ...FleetNavConfig.moreEntries,
  ]) {
    if (e.route == route) return e.isVisible(session);
  }
  return route == '/activities';
}

/// The menu for [session]. What it may not open is left out, and so are rows
/// and groups with nothing in them.
List<OwnerMenuGroup> ownerMenuGroups(AppLocalizations l, FleetSession session) {
  final all = [
    OwnerMenuGroup(l.owWork, [
      OwnerMenuRow(l.owTripsBookings, Icons.route_outlined, [
        OwnerMenuLink('/gps/trips', l.owPastTrips, Icons.route_outlined),
        OwnerMenuLink('/bookings', l.owBookings, Icons.event_note_outlined),
      ]),
      OwnerMenuRow.one(
        OwnerMenuLink(
          '/fleet/assignments',
          l.owWhoDrivesWhat,
          Icons.groups_outlined,
        ),
      ),
      OwnerMenuRow.one(
        OwnerMenuLink(
          '/fleet/maintenance',
          l.owServiceRepair,
          Icons.build_outlined,
        ),
      ),
      OwnerMenuRow(l.owZonesParking, Icons.fence_outlined, [
        OwnerMenuLink('/gps/geofences', l.owZones, Icons.fence_outlined),
        OwnerMenuLink(
          '/gps/parking',
          l.owParking,
          Icons.local_parking_outlined,
        ),
      ]),
      OwnerMenuRow(l.owLockTheft, Icons.lock_outline_rounded, [
        OwnerMenuLink(
          '/guardian-ai',
          l.owTheftProtection,
          Icons.shield_outlined,
        ),
        OwnerMenuLink(
          '/gps/commands',
          l.owLockStopEngine,
          Icons.power_settings_new_rounded,
        ),
        OwnerMenuLink(
          '/gps/incidents',
          l.owAlertsByKind,
          Icons.warning_amber_rounded,
        ),
      ]),
    ]),
    OwnerMenuGroup(l.owMoneyPapers, [
      OwnerMenuRow.one(
        OwnerMenuLink('/gps/fuel', l.owFuel, Icons.local_gas_station_outlined),
      ),
      OwnerMenuRow(l.owEarningsPay, Icons.payments_outlined, [
        OwnerMenuLink('/earnings', l.owEarnings, Icons.payments_outlined),
        OwnerMenuLink(
          '/finance',
          l.owDriverPay,
          Icons.account_balance_wallet_outlined,
        ),
      ]),
      OwnerMenuRow(l.owReports, Icons.bar_chart_rounded, [
        OwnerMenuLink('/more/reports', l.owAllReports, Icons.bar_chart_rounded),
        OwnerMenuLink('/gps/mileage', l.owKmDriven, Icons.speed_rounded),
        OwnerMenuLink('/activities', l.owRecentActivity, Icons.history_rounded),
      ]),
      OwnerMenuRow.one(
        OwnerMenuLink('/documents', l.owPapers, Icons.description_outlined),
      ),
    ]),
    OwnerMenuGroup(l.owYou, [
      OwnerMenuRow.one(
        OwnerMenuLink(
          '/notifications',
          l.owNotifications,
          Icons.notifications_outlined,
        ),
      ),
      OwnerMenuRow(l.owProfileSettings, Icons.person_outline_rounded, [
        OwnerMenuLink('/profile', l.owProfile, Icons.person_outline_rounded),
        OwnerMenuLink(
          '/settings',
          l.owSettings,
          Icons.settings_outlined,
          sub: l.owSettingsSub,
        ),
      ]),
      OwnerMenuRow.one(
        OwnerMenuLink('/help-support', l.owHelp, Icons.help_outline_rounded),
      ),
      OwnerMenuRow.one(
        OwnerMenuLink('/ai', l.owAskAi, Icons.chat_outlined),
      ),
    ]),
  ];

  OwnerMenuRow? allowed(OwnerMenuRow row) {
    final links = [
      for (final link in row.links)
        if (ownerCanOpen(session, link.route)) link,
    ];
    return switch (links.length) {
      0 => null,
      // "Trips and bookings" without bookings is just "Past trips".
      1 => OwnerMenuRow.one(links.first),
      _ => OwnerMenuRow(row.title, row.icon, links),
    };
  }

  return [
    for (final group in all)
      OwnerMenuGroup(
        group.title,
        group.rows.map(allowed).whereType<OwnerMenuRow>().toList(),
      ),
  ].where((group) => group.rows.isNotEmpty).toList();
}
