import 'package:flutter/material.dart';
import '../../features/auth/domain/auth_models.dart';

class FleetNavTab {
  const FleetNavTab({
    required this.id,
    required this.label,
    required this.icon,
    required this.activeIcon,
    required this.path,
    this.matchPaths = const [],
  });

  final String id;
  final String label;
  final IconData icon;
  final IconData activeIcon;
  final String path;

  /// Extra path prefixes that should highlight this tab (longest match wins).
  final List<String> matchPaths;

  bool matchesLocation(String loc) {
    final candidates = [path, ...matchPaths];
    for (final p in candidates) {
      if (loc == p || loc.startsWith('$p/')) return true;
    }
    return false;
  }
}

class MoreMenuEntry {
  const MoreMenuEntry({
    required this.label,
    required this.icon,
    required this.route,
    required this.isVisible,
    this.comingSoonSprint,
  });

  final String label;
  final IconData icon;
  final String route;
  final bool Function(FleetSession session) isVisible;
  final String? comingSoonSprint;
}

abstract final class FleetNavConfig {
  static const dashboard = FleetNavTab(
    id: 'dashboard',
    label: 'Overview',
    icon: Icons.grid_view_outlined,
    activeIcon: Icons.grid_view_rounded,
    path: '/dashboard',
  );

  static const fleet = FleetNavTab(
    id: 'fleet',
    label: 'Vehicles',
    // Mockup owner shell: car icon (not truck).
    icon: Icons.directions_car_outlined,
    activeIcon: Icons.directions_car_filled_rounded,
    path: '/fleet',
  );

  static const trips = FleetNavTab(
    id: 'trips',
    label: 'Trips',
    icon: Icons.route_outlined,
    activeIcon: Icons.route_rounded,
    path: '/trips',
  );

  /// Driver bottom-nav label for the shared trips route.
  static const myTrips = FleetNavTab(
    id: 'trips',
    label: 'My Trips',
    icon: Icons.route_outlined,
    activeIcon: Icons.route_rounded,
    path: '/trips',
  );

  static const attendance = FleetNavTab(
    id: 'attendance',
    label: 'Attendance',
    icon: Icons.access_time_outlined,
    activeIcon: Icons.access_time_filled_rounded,
    path: '/attendance',
  );

  static const ai = FleetNavTab(
    id: 'ai',
    label: 'AI',
    icon: Icons.auto_awesome_outlined,
    activeIcon: Icons.auto_awesome_rounded,
    path: '/ai',
  );

  static const more = FleetNavTab(
    id: 'more',
    label: 'More',
    icon: Icons.apps_outlined,
    activeIcon: Icons.apps_rounded,
    path: '/more',
  );

  static const tracking = FleetNavTab(
    id: 'tracking',
    label: 'GPS',
    icon: Icons.my_location_outlined,
    activeIcon: Icons.my_location,
    path: '/live',
  );

  static const notifications = FleetNavTab(
    id: 'notifications',
    label: 'Inbox',
    icon: Icons.notifications_outlined,
    activeIcon: Icons.notifications_rounded,
    path: '/notifications',
  );

  static const profile = FleetNavTab(
    id: 'profile',
    label: 'Profile',
    icon: Icons.person_outline_rounded,
    activeIcon: Icons.person_rounded,
    path: '/profile',
  );

  static const drivers = FleetNavTab(
    id: 'drivers',
    label: 'Drivers',
    icon: Icons.groups_outlined,
    activeIcon: Icons.groups_rounded,
    path: '/more/drivers',
  );

  static const bookings = FleetNavTab(
    id: 'bookings',
    label: 'Bookings',
    icon: Icons.event_note_outlined,
    activeIcon: Icons.event_note_rounded,
    path: '/bookings',
  );

  static const map = FleetNavTab(
    id: 'map',
    label: 'Map',
    icon: Icons.map_outlined,
    activeIcon: Icons.map_rounded,
    path: '/fleet/map',
    matchPaths: ['/fleet/map'],
  );

  /// Owner / staff fuel overview (not driver receipt capture).
  static const fuelOps = FleetNavTab(
    id: 'fuel',
    label: 'Fuel',
    icon: Icons.local_gas_station_outlined,
    activeIcon: Icons.local_gas_station_rounded,
    path: '/fuel',
    matchPaths: ['/fuel', '/gps/fuel'],
  );

  static const alertsTab = FleetNavTab(
    id: 'alerts',
    label: 'Alerts',
    icon: Icons.notifications_active_outlined,
    activeIcon: Icons.notifications_active_rounded,
    path: '/alerts',
    matchPaths: ['/alerts'],
  );

  static const ownerHome = FleetNavTab(
    id: 'dashboard',
    label: 'Home',
    icon: Icons.home_outlined,
    activeIcon: Icons.home_rounded,
    path: '/dashboard',
  );

  static const ownerMenu = FleetNavTab(
    id: 'more',
    label: 'Menu',
    icon: Icons.menu_rounded,
    activeIcon: Icons.menu_rounded,
    path: '/more',
    // Opened from Menu, though the paths look like the Vehicles tab.
    matchPaths: ['/fleet/maintenance', '/fleet/assignments', '/gps/trips'],
  );

  static const finance = FleetNavTab(
    id: 'finance',
    label: 'Finance',
    icon: Icons.account_balance_wallet_outlined,
    activeIcon: Icons.account_balance_wallet_rounded,
    path: '/finance',
  );

  static const reports = FleetNavTab(
    id: 'reports',
    label: 'Reports',
    icon: Icons.bar_chart_outlined,
    activeIcon: Icons.bar_chart_rounded,
    path: '/more/reports',
  );

  static const users = FleetNavTab(
    id: 'users',
    label: 'Users',
    icon: Icons.manage_accounts_outlined,
    activeIcon: Icons.manage_accounts_rounded,
    path: '/users',
  );

  /// Catalog of all known shell tabs (used for route registration helpers).
  static const allTabs = [
    dashboard,
    fleet,
    trips,
    myTrips,
    attendance,
    ai,
    more,
    tracking,
    notifications,
    profile,
    drivers,
    bookings,
    map,
    fuelOps,
    alertsTab,
    finance,
    reports,
    users,
  ];

  /// Owner Tracking More — Fuel analytics and GPS trips cover fuel and trips
  /// (plain Fuel / Trips tiles removed as duplicates).
  static const ownerMoreEntries = [
    MoreMenuEntry(
      label: 'Fuel analytics',
      icon: Icons.local_gas_station_outlined,
      route: '/gps/fuel',
      isVisible: _ownerTrackerOps,
    ),
    MoreMenuEntry(
      label: 'Assignments',
      icon: Icons.event_available_outlined,
      route: '/fleet/assignments',
      isVisible: _fleetAssignmentsMenu,
    ),
    MoreMenuEntry(
      label: 'Bookings',
      icon: Icons.event_note_outlined,
      route: '/bookings',
      isVisible: _bookingsMenu,
    ),
    MoreMenuEntry(
      label: 'Maintenance',
      icon: Icons.build_outlined,
      route: '/fleet/maintenance',
      isVisible: _maintenanceMenu,
    ),
    MoreMenuEntry(
      label: 'Reports',
      icon: Icons.bar_chart_outlined,
      route: '/more/reports',
      isVisible: _reportsMenu,
    ),
    MoreMenuEntry(
      label: 'Geofences',
      icon: Icons.fence_outlined,
      route: '/gps/geofences',
      isVisible: _ownerTrackerOps,
    ),
    MoreMenuEntry(
      label: 'Parking',
      icon: Icons.local_parking_outlined,
      route: '/gps/parking',
      isVisible: _ownerTrackerOps,
    ),
    MoreMenuEntry(
      label: 'GPS trips',
      icon: Icons.timeline_outlined,
      route: '/gps/trips',
      isVisible: _ownerTrackerOps,
    ),
    MoreMenuEntry(
      label: 'GPS commands',
      icon: Icons.power_settings_new_outlined,
      route: '/gps/commands',
      isVisible: _gpsCommandsMenu,
    ),
    MoreMenuEntry(
      label: 'Incident center',
      icon: Icons.emergency_outlined,
      route: '/gps/incidents',
      isVisible: _ownerTrackerOps,
    ),
    MoreMenuEntry(
      label: 'Mileage',
      icon: Icons.speed_outlined,
      route: '/gps/mileage',
      isVisible: _ownerTrackerOps,
    ),
    MoreMenuEntry(
      label: 'Guardian AI',
      icon: Icons.shield_outlined,
      route: '/guardian-ai',
      isVisible: _guardianMenu,
    ),
    MoreMenuEntry(
      label: 'Fleet Alerts',
      icon: Icons.notifications_active_outlined,
      route: '/alerts',
      isVisible: _alertsMenu,
    ),
    MoreMenuEntry(
      label: 'My earnings',
      icon: Icons.payments_outlined,
      route: '/earnings',
      isVisible: _ownerFinance,
    ),
    MoreMenuEntry(
      label: 'Settlements',
      icon: Icons.account_balance_wallet_outlined,
      route: '/finance',
      isVisible: _ownerFinance,
    ),
    MoreMenuEntry(
      label: 'Notifications',
      icon: Icons.notifications_outlined,
      route: '/notifications',
      isVisible: _alwaysEntry,
    ),
    MoreMenuEntry(
      label: 'Settings',
      icon: Icons.settings_outlined,
      route: '/settings',
      isVisible: _alwaysEntry,
    ),
    MoreMenuEntry(
      label: 'Profile',
      icon: Icons.person_outline_rounded,
      route: '/profile',
      isVisible: _alwaysEntry,
    ),
    MoreMenuEntry(
      label: 'Help',
      icon: Icons.help_outline_rounded,
      route: '/help-support',
      isVisible: _alwaysEntry,
    ),
  ];

  static const moreEntries = [
    MoreMenuEntry(
      label: 'Fuel',
      icon: Icons.local_gas_station_outlined,
      route: '/fuel',
      isVisible: _fuelMenu,
    ),
    MoreMenuEntry(
      label: 'Trips',
      icon: Icons.route_outlined,
      route: '/trips',
      isVisible: _tripsMenu,
    ),
    MoreMenuEntry(
      label: 'Bookings',
      icon: Icons.event_note_outlined,
      route: '/bookings',
      isVisible: _bookingsMenu,
    ),
    MoreMenuEntry(
      label: 'Maintenance',
      icon: Icons.build_outlined,
      route: '/fleet/maintenance',
      isVisible: _maintenanceMenu,
    ),
    MoreMenuEntry(
      label: 'Reports',
      icon: Icons.bar_chart_outlined,
      route: '/more/reports',
      isVisible: _reportsMenu,
    ),
    MoreMenuEntry(
      label: 'Geofences',
      icon: Icons.fence_outlined,
      route: '/gps/geofences',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'Parking',
      icon: Icons.local_parking_outlined,
      route: '/gps/parking',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'Assignments',
      icon: Icons.event_available_outlined,
      route: '/fleet/assignments',
      isVisible: _fleetAssignmentsMenu,
    ),
    MoreMenuEntry(
      label: 'Fleet live map',
      icon: Icons.map_outlined,
      route: '/fleet/map',
      isVisible: _fleetLiveMap,
    ),
    MoreMenuEntry(
      label: 'My tracking',
      icon: Icons.my_location_outlined,
      route: '/live',
      isVisible: _driverTracking,
    ),
    MoreMenuEntry(
      label: 'Drivers',
      icon: Icons.groups_outlined,
      route: '/more/drivers',
      isVisible: _driversMenu,
    ),
    MoreMenuEntry(
      label: 'Guardian AI',
      icon: Icons.shield_outlined,
      route: '/guardian-ai',
      isVisible: _guardianMenu,
    ),
    MoreMenuEntry(
      label: 'Fleet Alerts',
      icon: Icons.notifications_active_outlined,
      route: '/alerts',
      isVisible: _alertsMenu,
    ),
    MoreMenuEntry(
      label: 'SOS alerts',
      icon: Icons.sos_outlined,
      route: '/alerts/sos',
      isVisible: _sosAlertsMenu,
    ),
    MoreMenuEntry(
      label: 'Driving anomalies',
      icon: Icons.alt_route_outlined,
      route: '/alerts/anomalies',
      isVisible: _anomaliesMenu,
    ),
    MoreMenuEntry(
      label: 'GPS trips',
      icon: Icons.route_outlined,
      route: '/gps/trips',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'GPS commands',
      icon: Icons.power_settings_new_outlined,
      route: '/gps/commands',
      isVisible: _gpsCommandsMenu,
    ),
    MoreMenuEntry(
      label: 'Incident center',
      icon: Icons.emergency_outlined,
      route: '/gps/incidents',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'Fuel analytics',
      icon: Icons.local_gas_station_outlined,
      route: '/gps/fuel',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'Mileage',
      icon: Icons.speed_outlined,
      route: '/gps/mileage',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'Documents',
      icon: Icons.folder_outlined,
      route: '/documents',
      isVisible: _documentsMenu,
    ),
    MoreMenuEntry(
      label: 'Finance',
      icon: Icons.account_balance_wallet_outlined,
      route: '/finance',
      isVisible: _financeMenu,
    ),
    // 'Users' is hidden until user management exists on mobile (the
    // /users route still opens the Coming Soon page for old deep links).
    MoreMenuEntry(
      label: 'Attendance',
      icon: Icons.access_time_outlined,
      route: '/attendance',
      isVisible: _driverWorkflow,
    ),
    MoreMenuEntry(
      label: 'Inspection',
      icon: Icons.fact_check_outlined,
      route: '/inspection',
      isVisible: _driverWorkflow,
    ),
    MoreMenuEntry(
      label: 'Earnings',
      icon: Icons.payments_outlined,
      route: '/earnings',
      isVisible: _driverWorkflow,
    ),
    MoreMenuEntry(
      label: 'Safety & fatigue',
      icon: Icons.health_and_safety_outlined,
      route: '/safety',
      isVisible: _driverWorkflow,
    ),
    MoreMenuEntry(
      label: 'My performance',
      icon: Icons.speed_outlined,
      route: '/performance',
      isVisible: _driverWorkflow,
    ),
    MoreMenuEntry(
      label: 'Timeline',
      icon: Icons.timeline_outlined,
      route: '/timeline',
      isVisible: _driverWorkflow,
    ),
    MoreMenuEntry(
      label: 'Emergency SOS',
      icon: Icons.sos,
      route: '/sos',
      isVisible: _driverWorkflow,
    ),
    MoreMenuEntry(
      label: 'Fatigue check',
      icon: Icons.visibility_outlined,
      route: '/fatigue/monitor',
      isVisible: _driverWorkflow,
    ),
    MoreMenuEntry(
      // EV & charging: the Electric Fleet video shows the driver seeing
      // charging stations in the app. With the dashboard Quick Actions
      // layout off (the default for staff/driver), the screen had no
      // menu entry anywhere — the video promise was unreachable.
      label: 'EV & charging',
      icon: Icons.ev_station_outlined,
      route: '/ev-charging',
      isVisible: _driverWorkflow,
    ),
    MoreMenuEntry(
      label: 'AI Assistant',
      icon: Icons.auto_awesome_outlined,
      route: '/ai',
      isVisible: _aiMenu,
    ),
    MoreMenuEntry(
      label: 'Notifications',
      icon: Icons.notifications_outlined,
      route: '/notifications',
      isVisible: _alwaysEntry,
    ),
    MoreMenuEntry(
      label: 'Settings',
      icon: Icons.settings_outlined,
      route: '/settings',
      isVisible: _alwaysEntry,
    ),
    MoreMenuEntry(
      label: 'Profile',
      icon: Icons.person_outline_rounded,
      route: '/profile',
      isVisible: _alwaysEntry,
    ),
    MoreMenuEntry(
      label: 'Help',
      icon: Icons.help_outline_rounded,
      route: '/help-support',
      isVisible: _alwaysEntry,
    ),
  ];

  /// GPS Operator — ops-focused More grid (no fleet-admin chrome, no non-GPS reports/documents, no SuperAdmin GPS commands).
  static const operatorMoreEntries = [
    MoreMenuEntry(
      label: 'Profile',
      icon: Icons.person_outline_rounded,
      route: '/profile',
      isVisible: _alwaysEntry,
    ),
    MoreMenuEntry(
      label: 'Notifications',
      icon: Icons.notifications_outlined,
      route: '/notifications',
      isVisible: _alwaysEntry,
    ),
    MoreMenuEntry(
      label: 'Incident center',
      icon: Icons.emergency_outlined,
      route: '/gps/incidents',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'Guardian AI',
      icon: Icons.shield_outlined,
      route: '/guardian-ai',
      isVisible: _guardianMenu,
    ),
    MoreMenuEntry(
      label: 'Geofences',
      icon: Icons.fence_outlined,
      route: '/gps/geofences',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'Parking',
      icon: Icons.local_parking_outlined,
      route: '/gps/parking',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'GPS trips',
      icon: Icons.route_outlined,
      route: '/gps/trips',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'Fuel analytics',
      icon: Icons.local_gas_station_outlined,
      route: '/gps/fuel',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'Mileage',
      icon: Icons.speed_outlined,
      route: '/gps/mileage',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'AI insights',
      icon: Icons.auto_awesome_outlined,
      route: '/gps/operator-ai',
      isVisible: _gpsOperatorOps,
    ),
    MoreMenuEntry(
      label: 'Support',
      icon: Icons.support_agent_outlined,
      route: '/help-support',
      isVisible: _alwaysEntry,
    ),
    MoreMenuEntry(
      label: 'About',
      icon: Icons.info_outline_rounded,
      route: '/legal/terms',
      isVisible: _alwaysEntry,
    ),
    MoreMenuEntry(
      label: 'Settings',
      icon: Icons.settings_outlined,
      route: '/settings',
      isVisible: _alwaysEntry,
    ),
  ];

  /// Fleet-management shell: Overview | Map | Vehicles | Drivers | More.
  static const fleetManagementTabs = [dashboard, map, fleet, drivers, more];

  /// Owner, Company Admin, Super Admin: Home | Vehicles | Alerts | Drivers |
  /// Menu. The map opens from Home and Vehicles.
  static const ownerTabs = [ownerHome, fleet, alertsTab, drivers, ownerMenu];

  static List<FleetNavTab> visibleTabs(FleetSession? session) {
    if (session == null) return const [];
    final List<FleetNavTab> tabs = session.isOwnerTracking
        ? ownerTabs
        : switch (session.primaryNavRole) {
            FleetRole.driver =>
              // Overview · My Trips · Attendance · Fuel · More
              const [dashboard, myTrips, attendance, fuelOps, more],
            FleetRole.driverManager => const [dashboard, drivers, trips, more],
            FleetRole.gpsOperator => const [
                dashboard,
                map,
                fleet,
                alertsTab,
                more
              ],
            // Bookings stay in More; Vehicles replaces Trips on the bar.
            FleetRole.dispatcher => fleetManagementTabs,
            FleetRole.accountant => const [
                dashboard,
                finance,
                reports,
                notifications,
                more
              ],
            FleetRole.owner ||
            FleetRole.fleetManager ||
            FleetRole.superAdmin ||
            FleetRole.tenantAdmin ||
            _ =>
              fleetManagementTabs,
          };
    // Drivers tab requires Driver.View — otherwise the router redirects
    // `/more/drivers*` → `/more`, which felt like "driver tap opens More".
    return [
      for (final tab in tabs)
        if ((tab.id != 'drivers' || session.canSeeDriversTab) &&
            // Same trap: without GPS.View `/alerts` bounces to the inbox.
            (tab.id != 'alerts' ||
                session.hasPermission(FleetPermissions.gpsView)))
          tab,
    ];
  }

  static List<MoreMenuEntry> visibleMoreEntries(FleetSession session) {
    final tabs = visibleTabs(session);
    final List<MoreMenuEntry> raw;
    if (session.isGpsOperator) {
      raw = operatorMoreEntries.where((e) => e.isVisible(session)).toList();
    } else if (session.isOwnerTracking) {
      raw = ownerMoreEntries.where((e) => e.isVisible(session)).toList();
    } else {
      raw = moreEntries.where((entry) => entry.isVisible(session)).toList();
    }
    return _dedupeMoreAgainstTabs(raw, tabs);
  }

  /// More grid only lists destinations that are not already bottom-nav tabs.
  static List<MoreMenuEntry> _dedupeMoreAgainstTabs(
    List<MoreMenuEntry> entries,
    List<FleetNavTab> tabs,
  ) {
    return [
      for (final entry in entries)
        if (!_isMoreRouteOnBottomBar(entry.route, tabs) &&
            !(entry.route == '/profile' && tabs.any((t) => t.id == 'profile')))
          entry,
    ];
  }

  static bool _isMoreRouteOnBottomBar(String route, List<FleetNavTab> tabs) {
    for (final tab in tabs) {
      // `/more` is the hub route only — not a prefix for `/more/drivers`, etc.
      if (tab.id == 'more') {
        if (route == tab.path) return true;
        continue;
      }
      for (final p in [tab.path, ...tab.matchPaths]) {
        if (route == p || route.startsWith('$p/')) return true;
      }
    }
    return false;
  }

  static bool isShellRoute(String path) {
    for (final tab in allTabs) {
      if (path == tab.path || path.startsWith('${tab.path}/')) return true;
    }
    if (path == '/more') return true;
    return _moreFeatureRoutes.any((route) => path.startsWith(route));
  }

  /// Picks the best bottom-nav index for [loc] (longest path match wins).
  static int indexForLocation(List<FleetNavTab> tabs, String loc) {
    // Drivers list/detail must never highlight the More hub. `/more` is a
    // prefix of `/more/drivers/:id`; without an explicit drivers-tab hit the
    // fallback below selected More and iOS ShellRoute showed the More screen.
    if (loc == '/more/drivers' || loc.startsWith('/more/drivers/')) {
      final driversIdx = tabs.indexWhere((t) => t.id == 'drivers');
      if (driversIdx >= 0) return driversIdx;
      final moreIdx = tabs.indexWhere((t) => t.id == 'more');
      if (moreIdx >= 0) return moreIdx;
    }

    final menuIdx = tabs.indexWhere(
      (t) =>
          t.id == 'more' &&
          t.matchPaths.any((p) => loc == p || loc.startsWith('$p/')),
    );
    if (menuIdx >= 0) return menuIdx;

    // GPS trip history/playback lives under /fleet/vehicles/:id/history.
    // Never highlight Live Map (/fleet/map) for that path — Owner Tracking's
    // primary tab is Live Map, and a longest-prefix mistake felt like a redirect.
    final isVehicleHistory =
        RegExp(r'^/fleet/vehicles/\d+/history').hasMatch(loc);
    if (isVehicleHistory ||
        loc == '/gps/trips' ||
        loc.startsWith('/gps/trips/')) {
      final tripsIdx = tabs.indexWhere((t) => t.id == 'trips');
      if (tripsIdx >= 0) return tripsIdx;
      final fleetIdx = tabs.indexWhere((t) => t.id == 'fleet');
      if (fleetIdx >= 0) return fleetIdx;
      final moreIdx = tabs.indexWhere((t) => t.id == 'more');
      if (moreIdx >= 0) return moreIdx;
    }

    var bestIndex = -1;
    var bestLength = -1;
    for (var i = 0; i < tabs.length; i++) {
      final tab = tabs[i];
      // Live Map must not steal highlight from vehicle detail/history under /fleet/.
      if (tab.id == 'map' &&
          loc.startsWith('/fleet/vehicles/') &&
          !loc.startsWith('/fleet/map')) {
        continue;
      }
      final candidates = [tab.path, ...tab.matchPaths];
      for (final p in candidates) {
        if (loc == p || loc.startsWith('$p/')) {
          if (p.length > bestLength) {
            bestLength = p.length;
            bestIndex = i;
          }
        }
      }
    }
    if (bestIndex >= 0) return bestIndex;
    if (isShellRoute(loc)) {
      final moreIdx = tabs.indexWhere((t) => t.id == 'more');
      if (moreIdx >= 0) return moreIdx;
    }
    return 0;
  }

  static const _moreFeatureRoutes = [
    '/live',
    '/guardian-ai',
    '/alerts',
    '/notifications',
    '/profile',
    '/attendance',
    '/fuel',
    '/inspection',
    '/documents',
    '/earnings',
    '/timeline',
    '/activities',
    '/settings',
    '/settings/location',
    '/settings/security-permissions',
    '/help-support',
    '/offline-queue',
    '/security',
    '/legal/',
    '/bookings',
    '/finance',
    '/users',
    '/ai',
    '/gps/',
    '/performance',
    '/safety',
    '/sos',
    '/voice',
    '/fatigue/',
    '/ev-charging',
  ];

  static bool _alwaysEntry(FleetSession _) => true;
  static bool _guardianMenu(FleetSession s) =>
      !s.isDriverOnly && s.hasPermission(FleetPermissions.guardianView);
  static bool _fleetLiveMap(FleetSession s) => s.canSeeFleetTab;
  static bool _fleetAssignmentsMenu(FleetSession s) => s.canSeeFleetAssignments;
  static bool _tripsMenu(FleetSession s) =>
      !s.isGpsOperator && s.canSeeTripsTab;
  static bool _driverTracking(FleetSession s) => s.isDriverSession;
  static bool _driversMenu(FleetSession s) =>
      !s.isGpsOperator && s.canSeeDriversTab;
  static bool _alertsMenu(FleetSession s) =>
      !s.isDriverOnly && s.hasPermission(FleetPermissions.gpsView);
  static bool _sosAlertsMenu(FleetSession s) =>
      _alertsMenu(s) && s.hasPermission(FleetPermissions.gpsAlertView);
  static bool _anomaliesMenu(FleetSession s) =>
      _alertsMenu(s) && s.hasPermission(FleetPermissions.vehicleView);
  static bool _maintenanceMenu(FleetSession s) =>
      !s.isDriverOnly &&
      !s.isGpsOperator &&
      s.hasPermission(FleetPermissions.maintenanceView);
  static bool _fuelMenu(FleetSession s) =>
      !s.isGpsOperator &&
      (s.hasPermission(FleetPermissions.fuelView) || s.isDriverSession);
  static bool _reportsMenu(FleetSession s) =>
      !s.isDriverOnly &&
      !s.isGpsOperator &&
      s.hasPermission(FleetPermissions.reportView);
  static bool _documentsMenu(FleetSession s) =>
      !s.isGpsOperator &&
      (s.isDriverSession || s.hasPermission(FleetPermissions.vehicleView));
  static bool _driverWorkflow(FleetSession s) => s.isDriverSession;
  static bool _bookingsMenu(FleetSession s) => s.canSeeBookingsTab;
  static bool _financeMenu(FleetSession s) => s.canSeeFinanceTab;
  static bool _ownerFinance(FleetSession s) => s.canSeeOwnerEarnings;
  static bool _aiMenu(FleetSession s) => s.canSeeAiTab;
  static bool _gpsOperatorOps(FleetSession s) =>
      s.isGpsOperator || s.hasRole(FleetRole.superAdmin);

  /// Device command hub — platform SUPER_ADMIN only (not Owner / Fleet Manager).
  static bool _gpsCommandsMenu(FleetSession s) => s.canUseGpsCommands;

  /// Owner Tracking — GPS tracker surfaces (playback, geofences).
  /// Require GPS.View so More entries are not dead links (router redirects otherwise).
  static bool _ownerTrackerOps(FleetSession s) =>
      s.isOwnerTracking && s.hasPermission(FleetPermissions.gpsView);
}
