import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../features/auth/data/auth_repository.dart';
import '../../features/auth/domain/auth_models.dart';
import '../../features/auth/presentation/login_screen.dart';
import 'not_found_screen.dart';
import 'owner_entry.dart';
import '../security/secure_screen.dart';
import '../../features/auth/presentation/splash_screen.dart';
import '../../features/auth/presentation/session_expired_screen.dart';
import '../../features/auth/presentation/forgot_password_screen.dart';
import '../../features/auth/presentation/reset_password_screen.dart';
import '../../features/dashboard/presentation/dashboard_screen.dart';
import '../../features/dashboard/presentation/owner_home_screen.dart';
import '../../features/dashboard/presentation/activities_screen.dart';
import '../../features/gps_operator/presentation/gps_trips_screen.dart';
import '../../features/gps_operator/presentation/gps_fuel_dashboard_screen.dart';
import '../../features/gps_operator/presentation/gps_mileage_dashboard_screen.dart';
import '../../features/guardian_ai/presentation/guardian_ai_screen.dart';
import '../../features/gps_operator/presentation/device_health_screen.dart';
import '../../features/gps_operator/presentation/gps_commands_hub_screen.dart';
import '../../features/gps_operator/presentation/incident_center_screen.dart';
import '../../features/gps_operator/presentation/geofence_operator_screen.dart';
import '../../features/gps_operator/presentation/parking_screen.dart';
import '../../features/gps_operator/presentation/operator_ai_screen.dart';
import '../../features/profile/presentation/profile_screen.dart';
import '../../features/performance/presentation/driver_performance_screen.dart';
import '../../features/notifications/presentation/notifications_screen.dart';
import '../../features/gps/presentation/live_map_screen.dart';
import '../../features/attendance/presentation/attendance_screen.dart';
import '../../features/timeline/presentation/timeline_screen.dart';
import '../../features/settings/presentation/settings_screen.dart';
import '../../features/settings/presentation/help_support_screen.dart';
import '../../features/settings/presentation/location_tracking_screen.dart';
import '../../features/settings/presentation/security_permissions_screen.dart';
import '../../features/settings/domain/settings_access.dart';
import '../../features/earnings/presentation/earnings_screen.dart';
import '../../features/settlements/presentation/settlements_screen.dart';
import '../../features/inspection/presentation/inspection_screen.dart';
import '../../features/navigation/presentation/trip_navigation_screen.dart';
import '../../features/offline/presentation/offline_queue_screen.dart';
import '../../features/voice/presentation/voice_command_screen.dart';
import '../../features/fatigue/presentation/fatigue_monitor_screen.dart';
import '../../features/fatigue/presentation/fatigue_response_screen.dart';
import '../../features/safety/presentation/safety_dashboard_screen.dart';
import '../../features/sos/presentation/sos_screen.dart';
import '../../features/sos_dispatch/presentation/sos_dispatch_screen.dart';
import '../../features/security/presentation/security_status_screen.dart';
import '../../features/legal/presentation/legal_document_screen.dart';
import '../../features/payments/presentation/collect_payment_screen.dart';
import '../../features/fleet/presentation/fleet_hub_screen.dart';
import '../../features/fleet/presentation/fleet_assignments_screen.dart';
import '../../features/fleet/presentation/fleet_live_map_screen.dart';
import '../../features/fleet/domain/vehicle_group.dart';
import '../../features/fleet/presentation/owner/owner_map_screen.dart';
import '../../features/fleet/presentation/owner/owner_vehicle_screen.dart';
import '../../features/fleet/presentation/owner/owner_vehicles_screen.dart';
import '../../features/fleet/presentation/vehicle_detail_screen.dart';
import '../../features/fleet/presentation/vehicle_history_screen.dart';
import '../../features/fleet/presentation/vehicle_live_tracking_screen.dart';
import '../../features/ai/presentation/ai_assistant_chat_screen.dart';
import '../../features/ai/presentation/ai_assistant_home_screen.dart';
import '../../features/more/presentation/more_screen.dart';
import '../../features/more/presentation/owner_menu_screen.dart';
import '../../features/drivers/presentation/drivers_list_screen.dart';
import '../../features/drivers/presentation/owner_drivers_screen.dart';
import '../../features/drivers/presentation/driver_detail_screen.dart';
import '../../features/drivers/presentation/driver_form_screen.dart';
import '../../features/ops_trips/presentation/trips_entry_screen.dart';
import '../../features/ops_trips/presentation/trip_detail_entry_screen.dart';
import '../../features/bookings/presentation/bookings_queue_screen.dart';
import '../../features/bookings/presentation/booking_detail_screen.dart';
import '../../features/alerts/presentation/alerts_screen.dart';
import '../../features/alerts/presentation/owner_alerts_screen.dart';
import '../../features/anomalies/presentation/anomalies_screen.dart';
import '../../features/fuel_management/presentation/fuel_history_screen.dart';
import '../../features/fuel_management/presentation/fuel_level_screen.dart';
import '../../features/maintenance/presentation/maintenance_hub_screen.dart';
import '../../features/maintenance/presentation/maintenance_detail_screens.dart';
import '../../features/maintenance/presentation/driver_maintenance_screen.dart';
import '../../features/staff_fuel/presentation/fuel_entry_screen.dart';
import '../../features/staff_fuel/presentation/staff_fuel_list_screen.dart';
import '../../features/compliance/presentation/documents_entry_screen.dart';
import '../../features/ev/presentation/ev_charging_screen.dart';
import '../../features/reports/presentation/reports_hub_screen.dart';
import '../../core/navigation/fleet_nav_config.dart';
import '../../core/subscription/company_account_pause.dart';
import '../../features/subscription/presentation/account_paused_screen.dart';
import '../../shared/widgets/app_shell.dart';

/// Numeric `:id` path parameter. Non-numeric ids are bounced to the
/// dashboard by the top-level redirect, so this only falls back to 0 if a
/// builder is reached anyway (the screen then shows its not-found state).
int _idParam(GoRouterState state) =>
    int.tryParse(state.pathParameters['id'] ?? '') ?? 0;

/// `/trips/:id?kind=booking`: the id is a booking id, not a trip id.
bool _bookingKind(GoRouterState state) =>
    state.uri.queryParameters['kind'] == 'booking';

final routerProvider = Provider<GoRouter>((ref) {
  // `read`, not `watch`: watching the ChangeNotifier rebuilt a brand-new
  // GoRouter (back at /splash) on every auth notification — e.g. right after
  // login when company context hydrates — and left FCM tap handlers holding a
  // stale router. `refreshListenable` below re-runs redirects instead.
  final authNotifier = ref.read(authRepositoryProvider);
  final pauseNotifier = ref.read(companyAccountPauseProvider);

  // A paused notice belongs to one signed-in session; signing out clears it.
  void clearPauseOnSignOut() {
    if (!authNotifier.isLoggedIn) pauseNotifier.resume();
  }

  authNotifier.addListener(clearPauseOnSignOut);
  ref.onDispose(() => authNotifier.removeListener(clearPauseOnSignOut));

  return GoRouter(
    initialLocation: '/splash',
    redirect: (context, state) {
      final session = authNotifier.session;
      final isLoggedIn = authNotifier.isLoggedIn;
      // Prefer the full URI path over matchedLocation so nested pushes like
      // `/more/drivers/:id` are permission-checked on the real destination
      // (matchedLocation can lag/parent-match during ShellRoute transitions).
      final loc =
          state.uri.path.isNotEmpty ? state.uri.path : state.matchedLocation;
      final onLogin = loc == '/login';
      final onSplash = loc == '/splash';
      final onAuthFlow = onLogin ||
          onSplash ||
          loc == '/forgot-password' ||
          loc == '/reset-password' ||
          loc == '/session-expired';

      if (authNotifier.isLoading && onSplash) return null;

      // A malformed deep link (e.g. from a push payload) must not crash a
      // route builder with FormatException.
      final rawId = state.pathParameters['id'];
      if (rawId != null && int.tryParse(rawId) == null) {
        return isLoggedIn ? '/dashboard' : '/login';
      }

      if (onSplash) {
        if (isLoggedIn) return '/dashboard';
        return null;
      }

      if (!isLoggedIn && !onAuthFlow) {
        return authNotifier.sessionExpired ? '/session-expired' : '/login';
      }
      if (isLoggedIn && (onLogin || loc == '/session-expired' || onSplash)) {
        return '/dashboard';
      }

      // HTTP 402 "company account paused": only the notice and SOS stay open.
      final pausedTarget = pausedRedirect(
        isPaused: pauseNotifier.isPaused,
        isLoggedIn: isLoggedIn,
        location: loc,
      );
      if (pausedTarget != null) return pausedTarget;
      if (loc == accountPausedRoute) return null;

      if (session != null &&
          (loc.startsWith('/trips/') &&
              (loc.endsWith('/navigate') ||
                  loc.endsWith('/collect-payment')))) {
        if (!session.isDriverSession && !session.canSeeTripsTab) {
          return '/dashboard';
        }
      }

      if (session != null && FleetNavConfig.isShellRoute(loc)) {
        if (loc.startsWith('/fleet') && !session.canSeeFleetTab) {
          return '/dashboard';
        }
        if (loc.startsWith('/fleet/assignments') &&
            !session.canSeeFleetAssignments) {
          return '/dashboard';
        }
        if (RegExp(r'^/fleet/vehicles/\d+/device').hasMatch(loc) &&
            !session.canSeeTrackerHardware) {
          return '/fleet';
        }
        if (loc.startsWith('/trips') &&
            (session.isGpsOperator || !session.canSeeTripsTab)) {
          return '/dashboard';
        }
        if (loc.startsWith('/ai') && !session.canSeeAiTab) {
          return '/dashboard';
        }
        if (loc.startsWith('/bookings') && !session.canSeeBookingsTab) {
          return '/dashboard';
        }
        if (loc.startsWith('/finance') &&
            !session.canSeeFinanceTab &&
            !session.canSeeOwnerEarnings) {
          return '/dashboard';
        }
        if (loc.startsWith('/earnings') &&
            !session.isDriverSession &&
            !session.canSeeOwnerEarnings) {
          return '/dashboard';
        }
        if (loc.startsWith('/guardian-ai') &&
            (session.isDriverOnly ||
                !session.hasPermission(FleetPermissions.guardianView))) {
          return '/more';
        }
        if (loc.startsWith('/users') && !session.canSeeUsersTab) {
          return '/more';
        }
        if (loc.startsWith('/alerts') &&
            (session.isDriverOnly ||
                !session.hasPermission(FleetPermissions.gpsView))) {
          return '/notifications';
        }
        if ((loc == '/alerts/sos' &&
                !session.hasPermission(FleetPermissions.gpsAlertView)) ||
            (loc == '/alerts/anomalies' &&
                !session.hasPermission(FleetPermissions.vehicleView))) {
          return '/alerts';
        }
        if (loc.startsWith('/more/drivers') &&
            (session.isDriverOnly ||
                session.isGpsOperator ||
                !session.hasPermission(FleetPermissions.driverView))) {
          return '/more';
        }
        // Drivers see only their own read-only upcoming list under /more.
        final isDriverMaintenanceUpcoming =
            loc == '/more/maintenance/upcoming' && session.isDriverSession;
        if ((loc.startsWith('/fleet/maintenance') ||
                loc.startsWith('/more/maintenance')) &&
            !isDriverMaintenanceUpcoming &&
            (session.isDriverOnly ||
                session.isGpsOperator ||
                !session.hasPermission(FleetPermissions.maintenanceView))) {
          return '/more';
        }
        // Legacy More path → Fleet maintenance hub (drivers keep /more/maintenance/upcoming).
        if (!isDriverMaintenanceUpcoming &&
            (loc == '/more/maintenance' ||
                loc.startsWith('/more/maintenance/'))) {
          return loc.replaceFirst('/more/maintenance', '/fleet/maintenance');
        }
        if (loc.startsWith('/more/reports') &&
            (session.isDriverOnly ||
                session.isGpsOperator ||
                !session.hasPermission(FleetPermissions.reportView))) {
          return '/more';
        }
        if (loc == '/gps/commands' && !session.canUseGpsCommands) {
          return '/dashboard';
        }
        if (loc.startsWith('/gps/') &&
            loc != '/gps/commands' &&
            !session.canSeeGpsOperatorScreens) {
          return '/dashboard';
        }
        // Per-vehicle fuel level / history are fleet screens, not driver ones.
        if ((loc.startsWith('/fuel-level/') ||
                loc.startsWith('/fuel-history/')) &&
            session.isDriverOnly) {
          return '/dashboard';
        }
        if (loc.startsWith('/fuel') &&
            (session.isGpsOperator ||
                (!session.isDriverSession &&
                    !session.hasPermission(FleetPermissions.fuelView)))) {
          return '/dashboard';
        }
        if (loc.startsWith('/documents') &&
            (session.isGpsOperator ||
                (!session.isDriverSession &&
                    !session.hasPermission(FleetPermissions.vehicleView)))) {
          return '/dashboard';
        }
        if (loc == '/attendance' && !SettingsAccess.canSeeAttendance(session)) {
          return '/dashboard';
        }
        if ((loc == '/inspection' ||
                loc == '/sos' ||
                loc == '/voice' ||
                loc == '/performance' ||
                loc == '/safety' ||
                loc.startsWith('/fatigue/')) &&
            !session.isDriverSession) {
          return '/dashboard';
        }
        // Trip history / playback requires GPS.View (UI also gates the screen).
        if (RegExp(r'^/fleet/vehicles/\d+/history').hasMatch(loc) &&
            (session.isDriverOnly ||
                !session.hasPermission(FleetPermissions.gpsView))) {
          return '/fleet';
        }
        if (loc == '/live' && !session.isDriverSession) {
          return '/dashboard';
        }
        if (loc == '/security' &&
            !SettingsAccess.canSeeSecurityDiagnostics(session)) {
          return '/settings/security-permissions';
        }
        if (loc == '/settings/location' &&
            !SettingsAccess.canSeeLocationTracking(session)) {
          return '/settings';
        }
      }

      return null;
    },
    refreshListenable: Listenable.merge([authNotifier, pauseNotifier]),
    routes: [
      GoRoute(
        path: '/splash',
        builder: (_, __) => const SplashScreen(),
      ),
      GoRoute(
        path: '/',
        redirect: (_, __) => '/splash',
      ),
      GoRoute(
        path: '/login',
        builder: (_, __) => const LoginScreen(),
      ),
      GoRoute(
        path: '/forgot-password',
        builder: (_, __) => const ForgotPasswordScreen(),
      ),
      GoRoute(
        path: '/reset-password',
        builder: (_, state) => ResetPasswordScreen(
          initialToken: state.uri.queryParameters['token'],
        ),
      ),
      GoRoute(
        path: '/session-expired',
        builder: (_, __) => const SessionExpiredScreen(),
      ),
      GoRoute(
        path: accountPausedRoute,
        builder: (_, __) => const AccountPausedScreen(),
      ),
      GoRoute(
        path: '/trips/:id/navigate',
        builder: (_, state) => TripNavigationScreen(
          tripId: _idParam(state),
          isBookingId: _bookingKind(state),
        ),
      ),
      // Full-screen live tracking (no bottom nav), opened from "Track live".
      GoRoute(
        path: '/fleet/vehicles/:id/live',
        builder: (_, state) => VehicleLiveTrackingScreen(
          vehicleId: _idParam(state),
        ),
      ),
      GoRoute(
        path: '/trips/:id/collect-payment',
        builder: (_, state) => SecureScreen(
          child: CollectPaymentScreen(tripId: _idParam(state)),
        ),
      ),
      ShellRoute(
        builder: (context, state, child) => AppShell(child: child),
        routes: [
          GoRoute(
            path: '/dashboard',
            builder: (_, __) => const OwnerEntry(
              owner: OwnerHomeScreen(),
              others: DashboardScreen(),
            ),
          ),
          GoRoute(
            path: '/fleet',
            builder: (_, state) => OwnerEntry(
              owner: OwnerVehiclesScreen(
                group:
                    vehicleGroupFromStatus(state.uri.queryParameters['status']),
              ),
              others: const FleetHubScreen(),
            ),
            routes: [
              GoRoute(
                path: 'map',
                builder: (_, state) => OwnerEntry(
                  owner: OwnerMapScreen(
                    vehicleId: int.tryParse(
                      state.uri.queryParameters['vehicleId'] ?? '',
                    ),
                  ),
                  others: const FleetLiveMapScreen(),
                ),
              ),
              GoRoute(
                path: 'assignments',
                builder: (_, __) => const FleetAssignmentsScreen(),
              ),
              GoRoute(
                path: 'maintenance',
                builder: (_, __) => const MaintenanceHubScreen(),
                routes: [
                  GoRoute(
                    path: 'requests/:id',
                    builder: (_, state) => MaintenanceRequestDetailScreen(
                      requestId: _idParam(state),
                    ),
                  ),
                  GoRoute(
                    path: 'work-orders/:id',
                    builder: (_, state) => WorkOrderDetailScreen(
                      workOrderId: _idParam(state),
                    ),
                  ),
                ],
              ),
              // History is a sibling of vehicle detail (not nested under it).
              // Nesting kept VehicleDetailScreen (Live/tracker tabs) in the stack
              // when opening playback from Live Map, which felt like a redirect.
              GoRoute(
                path: 'vehicles/:id/history',
                builder: (_, state) {
                  final q = state.uri.queryParameters;
                  return VehicleHistoryScreen(
                    vehicleId: _idParam(state),
                    tripKey: q['tripKey'],
                    initialPreset: q['preset'],
                    initialFrom: DateTime.tryParse(q['from'] ?? ''),
                    initialTo: DateTime.tryParse(q['to'] ?? ''),
                    autoPlayFull: (q['play'] ?? '').toLowerCase() == 'full',
                  );
                },
              ),
              GoRoute(
                path: 'vehicles/:id',
                builder: (_, state) => OwnerEntry(
                  owner: OwnerVehicleScreen(vehicleId: _idParam(state)),
                  others: VehicleDetailScreen(vehicleId: _idParam(state)),
                ),
                routes: [
                  // "More details" on the owner's simple vehicle page.
                  GoRoute(
                    path: 'details',
                    builder: (_, state) => VehicleDetailScreen(
                      vehicleId: _idParam(state),
                    ),
                  ),
                  GoRoute(
                    path: 'device',
                    builder: (_, state) => DeviceHealthScreen(
                      vehicleId: _idParam(state),
                    ),
                  ),
                ],
              ),
            ],
          ),
          GoRoute(
            path: '/gps/trips',
            builder: (_, __) => const GpsTripsScreen(),
          ),
          GoRoute(
            path: '/gps/fuel',
            builder: (_, __) => const GpsFuelDashboardScreen(),
          ),
          GoRoute(
            path: '/guardian-ai',
            builder: (_, __) => const GuardianAiScreen(),
          ),
          GoRoute(
            path: '/gps/mileage',
            builder: (_, __) => const GpsMileageDashboardScreen(),
          ),
          GoRoute(
            path: '/gps/commands',
            builder: (_, __) => const GpsCommandsHubScreen(),
          ),
          GoRoute(
            path: '/gps/incidents',
            builder: (_, __) => const IncidentCenterScreen(),
          ),
          GoRoute(
            path: '/gps/geofences',
            builder: (_, __) => const GeofenceOperatorScreen(),
          ),
          GoRoute(
            path: '/gps/parking',
            builder: (_, __) => const ParkingScreen(),
          ),
          GoRoute(
            path: '/gps/operator-ai',
            builder: (_, __) => const OperatorAiScreen(),
          ),
          GoRoute(
            path: '/trips',
            builder: (_, __) => const TripsEntryScreen(),
            routes: [
              GoRoute(
                path: ':id',
                builder: (_, state) => TripDetailEntryScreen(
                  tripId: _idParam(state),
                  isBookingId: _bookingKind(state),
                ),
              ),
            ],
          ),
          GoRoute(
            path: '/ai',
            builder: (_, state) {
              final q = state.uri.queryParameters['q']?.trim();
              if (q != null && q.isNotEmpty) {
                return AiAssistantChatScreen(initialPrompt: q);
              }
              return const AiAssistantHomeScreen();
            },
            routes: [
              GoRoute(
                path: 'chat',
                builder: (_, state) => AiAssistantChatScreen(
                  initialPrompt: state.uri.queryParameters['q'],
                ),
              ),
            ],
          ),
          GoRoute(
            path: '/bookings',
            builder: (_, __) => const BookingsQueueScreen(),
            routes: [
              GoRoute(
                path: ':id',
                builder: (_, state) => BookingDetailScreen(
                  bookingId: _idParam(state),
                ),
              ),
            ],
          ),
          GoRoute(
            path: '/finance',
            builder: (_, __) => const SettlementsScreen(),
          ),
          GoRoute(
            path: '/users',
            builder: (_, __) => const ComingSoonScreen(
              title: 'Users',
            ),
          ),
          GoRoute(
            path: '/alerts',
            builder: (_, state) {
              final raw = state.uri.queryParameters['vehicleId'];
              final vehicleId = raw == null ? null : int.tryParse(raw);
              return OwnerEntry(
                owner: OwnerAlertsScreen(
                  vehicleId: vehicleId,
                  type: state.uri.queryParameters['type'],
                ),
                others: AlertsScreen(vehicleId: vehicleId),
              );
            },
            routes: [
              // Before ':id', or they are read as an alert id.
              GoRoute(
                path: 'sos',
                builder: (_, __) => const SosDispatchScreen(),
              ),
              GoRoute(
                path: 'anomalies',
                builder: (_, __) => const AnomaliesScreen(),
              ),
              GoRoute(
                path: ':id',
                builder: (_, state) => AlertDetailScreen(
                  alertId: _idParam(state),
                ),
              ),
            ],
          ),
          // Drivers are shell siblings of `/more` (not nested under MoreScreen).
          // Nesting under `/more` made detail pushes resolve to the More hub on
          // iOS ShellRoute transitions — same class of bug as vehicle history.
          GoRoute(
            path: '/more/drivers',
            builder: (_, __) => const OwnerEntry(
              owner: OwnerDriversScreen(),
              others: DriversListScreen(),
            ),
            routes: [
              GoRoute(
                path: 'new',
                builder: (_, __) => const DriverFormScreen(),
              ),
              GoRoute(
                path: ':id',
                // Driver documents and CNIC: no screenshots (FLAG_SECURE).
                builder: (_, state) => SecureScreen(
                  child: DriverDetailScreen(driverId: _idParam(state)),
                ),
                routes: [
                  GoRoute(
                    path: 'edit',
                    builder: (_, state) => DriverFormScreen(
                      driverId: _idParam(state),
                    ),
                  ),
                ],
              ),
            ],
          ),
          GoRoute(
            path: '/more',
            builder: (_, __) => const OwnerEntry(
              owner: OwnerMenuScreen(),
              others: MoreScreen(),
            ),
            routes: [
              // Driver-only read-only upcoming maintenance screen.
              GoRoute(
                path: 'maintenance/upcoming',
                builder: (_, __) => const DriverMaintenanceScreen(),
              ),
              // Legacy: redirect handled in top-level redirect above.
              GoRoute(
                path: 'maintenance',
                redirect: (_, state) {
                  final rest = state.uri.path.replaceFirst(
                    '/more/maintenance',
                    '',
                  );
                  return '/fleet/maintenance$rest';
                },
              ),
              GoRoute(
                path: 'reports',
                builder: (_, __) => const ReportsHubScreen(),
              ),
            ],
          ),
          GoRoute(
            path: '/live',
            builder: (_, __) => const LiveMapScreen(),
          ),
          GoRoute(
            path: '/sos',
            builder: (_, __) => const SosScreen(),
          ),
          GoRoute(
            path: '/notifications',
            builder: (_, __) => const NotificationsScreen(),
          ),
          GoRoute(
            path: '/profile',
            builder: (_, __) => const ProfileScreen(),
          ),
          GoRoute(
            path: '/performance',
            builder: (_, __) => const DriverPerformanceScreen(),
          ),
          GoRoute(
            path: '/safety',
            builder: (_, __) => const SafetyDashboardScreen(),
          ),
          GoRoute(
            path: '/attendance',
            builder: (_, __) => const AttendanceScreen(),
          ),
          GoRoute(
            path: '/fuel',
            builder: (_, __) => const FuelEntryScreen(),
            routes: [
              GoRoute(
                path: ':id',
                builder: (_, state) => StaffFuelDetailScreen(
                  logId: _idParam(state),
                ),
              ),
            ],
          ),
          GoRoute(
            path: '/fuel-level/:id',
            builder: (_, state) => FuelLevelScreen(vehicleId: _idParam(state)),
          ),
          GoRoute(
            path: '/fuel-history/:id',
            builder: (_, state) =>
                FuelHistoryScreen(vehicleId: _idParam(state)),
          ),
          GoRoute(
            path: '/inspection',
            builder: (_, __) => const InspectionScreen(),
          ),
          GoRoute(
            path: '/documents',
            builder: (_, __) =>
                const SecureScreen(child: DocumentsEntryScreen()),
          ),
          GoRoute(
            path: '/ev-charging',
            builder: (_, __) => const EvChargingScreen(),
          ),
          GoRoute(
            path: '/earnings',
            builder: (_, __) => const EarningsScreen(),
          ),
          GoRoute(
            path: '/timeline',
            builder: (_, __) => const TimelineScreen(),
          ),
          GoRoute(
            path: '/activities',
            builder: (_, __) => const ActivitiesScreen(),
          ),
          GoRoute(
            path: '/settings',
            builder: (_, __) => const SettingsScreen(),
          ),
          GoRoute(
            path: '/settings/location',
            builder: (_, __) => const LocationTrackingScreen(),
          ),
          GoRoute(
            path: '/settings/security-permissions',
            builder: (_, __) => const SecurityPermissionsScreen(),
          ),
          GoRoute(
            path: '/offline-queue',
            builder: (_, __) => const OfflineQueueScreen(),
          ),
          GoRoute(
            path: '/voice',
            builder: (_, __) => const VoiceCommandScreen(),
          ),
          GoRoute(
            path: '/fatigue/monitor',
            builder: (_, __) => const FatigueMonitorScreen(),
          ),
          GoRoute(
            path: '/fatigue/response',
            builder: (_, __) => const FatigueResponseScreen(),
          ),
          GoRoute(
            path: '/security',
            builder: (_, __) => const SecurityStatusScreen(),
          ),
          GoRoute(
            path: '/help-support',
            builder: (_, __) => const HelpSupportScreen(),
          ),
          GoRoute(
            path: '/legal/privacy',
            builder: (_, __) =>
                const LegalDocumentScreen(kind: LegalDocumentKind.privacy),
          ),
          GoRoute(
            path: '/legal/terms',
            builder: (_, __) =>
                const LegalDocumentScreen(kind: LegalDocumentKind.terms),
          ),
        ],
      ),
    ],
    errorBuilder: (context, state) => const NotFoundScreen(),
  );
});
