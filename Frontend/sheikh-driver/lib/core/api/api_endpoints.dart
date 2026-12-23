abstract class ApiEndpoints {
  // Auth
  static const staffLogin = '/auth/login';
  static const driverLogin = '/driver-app/auth/login';
  static const driverForgotPassword = '/driver-app/auth/forgot-password';
  static const driverResetPassword = '/driver-app/auth/reset-password';
  static const staffResetPassword = '/auth/reset-password';
  static const refreshToken = '/auth/refresh-token';
  static const logout = '/auth/logout';
  static const authMe = '/auth/me';
  static const companyContext = '/platform/company/context';
  static const companyContextAlias = '/tenants/me/company-context';
  /// Company branding incl. `effectiveTimeZone` (display timezone for GPS times).
  static const tenantBranding = '/tenants/branding';

  // Driver profile & dashboard
  static const driverProfile = '/driver-app/profile';
  static const driverDashboard = '/driver-app/dashboard';
  static const driverStatus = '/driver-app/status';

  // Trips
  static const trips = '/driver-app/trips';
  static String startTrip(int id) => '/driver-app/trips/$id/start';
  static String acceptTrip(int id) => '/driver-app/trips/$id/accept';
  static String arrivedTrip(int id) => '/driver-app/trips/$id/arrived';
  static String onboardTrip(int id) => '/driver-app/trips/$id/onboard';
  static String completeTrip(int id) => '/driver-app/trips/$id/complete';
  static String rejectTrip(int id) => '/driver-app/trips/$id/reject';
  static String tripPaymentSummary(int id) =>
      '/driver-app/trips/$id/payment-summary';
  static String collectTripPayment(int id) =>
      '/driver-app/trips/$id/collect-payment';
  static const tripLocation = '/driver-app/trips/location';
  static const tripLocationBatch = '/driver-app/location/batch';

  // Attendance
  static const attendanceCheckIn = '/driver-app/attendance/check-in';
  static const attendanceCheckOut = '/driver-app/attendance/check-out';
  static const attendanceHistory = '/driver-app/attendance/history';
  static const attendanceCorrectionRequest =
      '/driver-app/attendance/correction-request';

  /// Fleet Manager / Admin team board (Driver.View).
  static const teamAttendance = '/drivers/attendance/team';

  // Fuel
  static const fuelReceipts = '/driver-app/fuel-receipts';
  static const fuelReceiptsScan = '/driver-app/fuel-receipts/scan';
  static const fuelPumpOrder = '/driver-app/fuel/pump-order';

  // Notifications
  static const notifications = '/driver-app/notifications';
  static const notificationsUnreadCount =
      '/driver-app/notifications/unread-count';
  static const notificationsRead = '/driver-app/notifications/read';
  static const notificationsArchive = '/driver-app/notifications/archive';
  static const notificationsRestore = '/driver-app/notifications/restore';
  static String notificationById(int id) => '/driver-app/notifications/$id';
  static const deviceToken = '/ai/device-tokens';
  /// Sign-out: stop pushes for this user to this phone (body `{token}`).
  static const deviceTokenUnregister = '/ai/device-tokens/unregister';
  static const mobileHeartbeat = '/ai/presence/mobile-heartbeat';

  // Timeline
  static const timeline = '/driver-app/timeline';

  // Settings
  static const changePassword = '/users/change-password';
  static const appVersion = '/driver-app/app-version';

  // Subscription: what the signed-in user's company may use right now.
  static const myEntitlements = '/me/entitlements';

  // SOS
  static const sos = '/driver-app/sos';
  static String sosStatus(int id) => '/driver-app/sos/$id/status';

  // Fatigue detection
  static const fatigueActive = '/driver-app/fatigue/active';
  static const fatigueSignal = '/driver-app/fatigue/signal';
  static String fatigueAck(int id) => '/driver-app/fatigue/$id/ack';

  // Voice
  static const voiceCommands = '/driver-app/voice/commands';

  // Inspections
  static const inspectionTemplate = '/driver-app/inspection/template';
  static const inspectionVehicles = '/driver-app/inspection/vehicles';
  static const inspectionHistory = '/driver-app/inspection/history';
  static const inspectionSubmit = '/driver-app/inspection';

  // Documents
  static const documents = '/driver-app/documents';
  static const documentsUpload = '/driver-app/documents/upload';

  // Earnings
  static const earnings = '/driver-app/earnings';
  static const settlements = '/driver-app/settlements';

  /// Tenant-wide settlements (Owner / Settlement.View) — not driver-scoped.
  static const staffSettlements = '/settlements';

  /// Owner remaining share after driver share (Settlement.View).
  static const ownerEarnings = '/settlements/owner-earnings';

  // Device registration / security
  static const deviceRegister = '/driver-app/devices/register';

  /// ERP GPS Tracking module — same endpoint used by live map ETA.
  static const gpsEta = '/gps/eta';

  /// Server-side Routes proxy. Returns an encoded road polyline.
  /// One call per Trip Details view; the phone does not call Places or Geocoding.
  static const gpsPlannedRoute = '/gps/maps/planned-route';
  static const gpsLive = '/gps/live';

  /// Dedicated live-map roster (GPS.View + vehicle data-scope). Prefer over /Vehicles + /gps/live.
  static const gpsLiveFleet = '/gps/live/fleet';
  static const gpsFleetStatusLocal = '/gps/dashboard/fleet-status-local';
  static const gpsOperatorSummary = '/gps/dashboard/operator-summary';
  static const gpsOperatorInsights = '/gps/operator/insights';
  static const gpsHistoryReplayInsights = '/gps/history/replay/insights';
  static String gpsHistory(int vehicleId) => '/gps/history/$vehicleId';
  static const gpsHistoryReplay = '/gps/history/replay';
  static const clientTrackingLinks = '/gps/client-tracking-links';
  static String clientTrackingLinkRevoke(int id) =>
      '/gps/client-tracking-links/$id/revoke';
  static const fleetAnomalies = '/fleet/anomalies';
  static String fleetAnomalyReview(int id) => '/fleet/anomalies/$id/review';
  static const sosDispatchEvents = '/sos-dispatch/events';
  static String sosDispatchResolve(int id) =>
      '/sos-dispatch/events/$id/resolve';
  static const gpsTrips = '/gps/trips';
  static String gpsTripByKey(String tripKey) =>
      '/gps/trips/${Uri.encodeComponent(tripKey)}';
  static const gpsTripsReplay = '/gps/trips/replay';
  static const gpsTripsAnalytics = '/gps/trips/analytics';
  static const gpsLocationReverse = '/gps/location/reverse';
  static const gpsGeofences = '/gps/geofences';
  static String gpsCommandsSupported(int deviceId) =>
      '/gps/commands/supported/$deviceId';
  static const gpsCommandsSend = '/gps/commands/send';
  static String gpsCommandsByVehicle(int vehicleId) =>
      '/gps/commands/vehicle/$vehicleId';
  static String gpsCommandById(int id) => '/gps/commands/item/$id';
  static String gpsCommandApprove(int id) => '/gps/commands/$id/approve';
  static String gpsCommandCancel(int id) => '/gps/commands/$id/cancel';

  // Platform Super Admin — cross-company read
  static const adminCompanies = '/admin/companies';
  static const adminVehicles = '/admin/vehicles';

  // Fleet ops (staff)
  static const fleetDashboard = '/Fleet/dashboard';
  static const vehicles = '/Vehicles';
  static String vehicleById(int id) => '/Vehicles/$id';
  static String vehicleGps(int id) => '/Vehicles/$id/gps';
  static String vehicleDocuments(int id) => '/Vehicles/$id/documents';
  static String vehicleMaintenance(int id) => '/Vehicles/$id/maintenance';
  static String vehicleFuel(int id) => '/Vehicles/$id/fuel';
  static String vehicleAssignDriver(int id) => '/Vehicles/$id/assign-driver';

  // Drivers (staff)
  static const drivers = '/drivers';
  static const driversStats = '/drivers/stats';
  static String driverById(int id) => '/drivers/$id';
  static String driverPatchStatus(int id) => '/drivers/$id/status';
  static String driverAssignVehicle(int id) => '/drivers/$id/assign-vehicle';
  static String driverUnassignVehicle(int id) =>
      '/drivers/$id/unassign-vehicle';
  static String driverTransferVehicle(int id) =>
      '/drivers/$id/transfer-vehicle';
  static String driverAssignments(int id) => '/drivers/$id/assignments';
  static String driverPerformance(int id) => '/drivers/$id/performance/summary';
  static const driverAppPerformanceScore = '/driver-app/performance/score';
  static const driverEvStatus = '/driver-app/ev/status';
  static const driverVehicleDocExpiries =
      '/driver-app/vehicle/documents/expiring';
  static const driverUpcomingMaintenance =
      '/driver-app/maintenance/upcoming';
  static String driverViolations(int id) => '/drivers/$id/violations';
  static String driverAttendance(int id) => '/drivers/$id/attendance';
  static String driverDocuments(int id) => '/drivers/$id/documents';
  static const driverRanking = '/gps/analytics/drivers/ranking';

  // Ops trips (staff) — distinct from driver-app /trips
  static const opsTrips = '/trips';
  static const opsTripsDashboard = '/trips/dashboard';
  static const opsTripsLive = '/trips/live';
  static String opsTripById(int id) => '/trips/$id';
  static String opsTripStatus(int id) => '/trips/$id/status';
  static String opsTripAssignDriver(int id) => '/trips/$id/assign-driver';
  static String opsTripAssignVehicle(int id) => '/trips/$id/assign-vehicle';
  static String opsTripFromBooking(int bookingId) =>
      '/trips/from-booking/$bookingId';

  // Bookings (dispatcher)
  static const bookings = '/bookings';
  static String bookingById(int id) => '/bookings/$id';
  static String bookingAssignDriver(int id) => '/bookings/$id/assign-driver';
  static String bookingAssignVehicle(int id) => '/bookings/$id/assign-vehicle';
  static String bookingStatus(int id) => '/bookings/$id/status';

  // GPS alerts
  static const gpsAlertEvents = '/gps/alerts/events';
  static const gpsAlertStats = '/gps/alerts/stats';
  static const gpsFuelAnalytics = '/gps/analytics/fuel';
  // Fuel Management (sensor-based monitoring)
  static const fuelDashboard = '/fuel/dashboard';
  static const fuelFleetStatus = '/fuel/fleet-status';
  static String fuelVehicleCurrent(int id) => '/fuel/vehicles/$id/current';
  static String fuelVehicleHistory(int id) => '/fuel/vehicles/$id/history';
  static const fuelRefillEvents = '/fuel/refill-events';
  static const fuelTheftAlerts = '/fuel/alerts';
  static const fuelSensors = '/fuel/sensors';
  static const fuelConfig = '/fuel/config';
  static String gpsAlertEventById(int id) => '/gps/alerts/events/$id';
  static String gpsAlertRead(int id) => '/gps/alerts/events/$id/read';
  static String gpsAlertAcknowledge(int id) =>
      '/gps/alerts/events/$id/acknowledge';
  static const gpsAlertBulkAcknowledge = '/gps/alerts/events/bulk-acknowledge';
  static String gpsAlertAssign(int id) => '/gps/alerts/events/$id/assign';
  static const gpsAlertBulkAssign = '/gps/alerts/events/bulk-assign';
  static String gpsAlertResolve(int id) => '/gps/alerts/events/$id/resolve';
  static String gpsAlertArchive(int id) => '/gps/alerts/events/$id/archive';

  // Staff notifications (vs driver-app proxy)
  static const staffNotifications = '/notifications';
  static const staffNotificationsUnreadCount = '/notifications/unread-count';
  static const staffNotificationsRead = '/notifications/read';
  static const staffNotificationsArchive = '/notifications/archive';
  static const staffNotificationsRestore = '/notifications/restore';
  static String staffNotificationById(int id) => '/notifications/$id';
  // Alert SMS to the signed-in user's own number (same API as the web ERP)
  static const staffNotificationPreferences = '/notifications/preferences';
  static const staffSmsStatus = '/notifications/sms/status';
  static const staffSmsTest = '/notifications/sms/test';

  // Maintenance (staff)
  static const maintenanceDashboard = '/Maintenance/dashboard';
  static const maintenanceRequests = '/Maintenance/requests';
  static String maintenanceRequestById(int id) => '/Maintenance/requests/$id';
  static String maintenanceRequestApprove(int id) =>
      '/Maintenance/requests/$id/approve';
  static String maintenanceRequestReject(int id) =>
      '/Maintenance/requests/$id/reject';
  static String maintenanceRequestConvert(int id) =>
      '/Maintenance/requests/$id/convert';
  static const maintenanceRequestStats = '/Maintenance/requests/stats';
  static const maintenanceComplianceSummary = '/Maintenance/compliance-summary';
  static const maintenanceSchedules = '/Maintenance/schedules';
  static String maintenanceScheduleWorkOrder(int id) =>
      '/Maintenance/schedules/$id/work-order';
  static const workOrders = '/WorkOrders';
  static String workOrderById(int id) => '/WorkOrders/$id';
  static String workOrderStatus(int id) => '/WorkOrders/$id/status';
  static const workOrderStats = '/WorkOrders/stats';

  // Staff fuel
  static const fuelLogs = '/FuelLogs';
  static String fuelLogById(int id) => '/FuelLogs/$id';

  // Compliance documents (staff)
  static const fleetCompliance = '/Fleet/compliance';

  // Reports
  static const fleetReports = '/fleet-reports';

  // AI Copilot (AiChatGateway + Tool Engine)
  static const aiChat = '/ai/chat';
  static const aiChatSessions = '/ai/chat/sessions';
  static String aiChatMessages(String sessionId) =>
      '/ai/chat/sessions/$sessionId/messages';
  static const aiChatProviderHealth = '/ai/chat/provider-health';
  static const aiChatTools = '/ai/chat/tools';

  // CargoClear ERP
  static const cargoDashboardSummary = '/cargo-clearance/dashboard/summary';
  static const cargoShipments = '/cargo-clearance/shipments';
  static String cargoShipmentById(int id) => '/cargo-clearance/shipments/$id';
  static String cargoShipmentTracking(int id) =>
      '/cargo-clearance/shipments/$id/tracking';
  static String cargoShipmentCustoms(int id) =>
      '/cargo-clearance/shipments/$id/customs';
  static String cargoDeliveryComplete(int deliveryId) =>
      '/cargo-clearance/deliveries/$deliveryId/complete';
}
