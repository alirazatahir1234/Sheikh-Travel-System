import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { ShellComponent } from './layout/shell/shell.component';
import { authGuard } from './core/guards/auth.guard';
import { driverOnlyGuard, driverWorkspaceGuard } from './core/guards/driver-workspace.guard';
import { permissionGuard } from './core/guards/permission.guard';
import { productHomeGuard } from './core/guards/product-home.guard';
import { mcpConsoleGuard } from './core/guards/mcp-console.guard';
import { guestCanMatch } from './core/guards/guest.guard';
import { subscriptionAccessGuard } from './core/subscription/subscription-access.guard';
import { WebsiteShellComponent } from './modules/website/website-shell.component';

const routes: Routes = [
  { path: 'auth', loadChildren: () => import('./modules/auth/auth.module').then(m => m.AuthModule) },
  { path: 'login', redirectTo: 'auth/login', pathMatch: 'full' },
  {
    // The earlier full-screen preview of the fleet screens: each address redirects to the same screen,
    // which now opens inside the ERP layout at /vehicles, /drivers or /fleet/assignments.
    path: 'fleet-v2',
    loadChildren: () => import('./features/fleet-v2/fleet.routes').then(m => m.FLEET_V2_REDIRECTS)
  },

  {
    path: 'rate/:token',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/trip-feedback/trip-feedback.page').then(m => m.TripFeedbackPage),
      },
    ],
  },
  {
    path: 'guardian-ai/share/:token',
    loadComponent: () =>
      import('./features/guardian-ai/guardian-live-share.component').then(m => m.GuardianLiveShareComponent),
    title: 'SheikhGo Guardian AI · Live Recovery Share',
  },

  // Always-public legal pages (Play Store / compliance — available while signed in too)
  {
    path: 'privacy-policy',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () => import('./modules/website/pages/legal/privacy.page').then(m => m.PrivacyPage),
      },
    ],
  },
  {
    path: 'terms-and-conditions',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () => import('./modules/website/pages/legal/terms.page').then(m => m.TermsPage),
      },
    ],
  },
  {
    path: 'cookie-policy',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () => import('./modules/website/pages/legal/cookie.page').then(m => m.CookiePage),
      },
    ],
  },
  {
    path: 'delete-account',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/legal/delete-account.page').then(m => m.DeleteAccountPage),
      },
    ],
  },

  // Always-public marketing pages (no ERP path clash — ERP module lives at /gps-tracking/*)
  {
    path: 'gps-alerts',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/gps-alerts/gps-alerts.page').then(m => m.GpsAlertsPage),
      },
    ],
  },
  {
    path: 'live-tracking',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/live-tracking/live-tracking.page').then(m => m.LiveTrackingPage),
      },
    ],
  },
  {
    path: 'driver-performance',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/driver-performance/driver-performance.page').then(m => m.DriverPerformancePage),
      },
    ],
  },
  {
    path: 'driver-ratings',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/driver-ratings/driver-ratings.page').then(m => m.DriverRatingsPage),
      },
    ],
  },
  {
    path: 'predictive-maintenance',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/predictive-maintenance/predictive-maintenance.page').then(m => m.PredictiveMaintenancePage),
      },
    ],
  },
  {
    path: 'accident-risk',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/accident-risk/accident-risk.page').then(m => m.AccidentRiskPage),
      },
    ],
  },
  {
    path: 'client-tracking',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/client-tracking/client-tracking.page').then(m => m.ClientTrackingPage),
      },
    ],
  },
  // Public marketing: fleet AI inventory (always reachable, including signed-in users).
  {
    path: 'ai-solutions',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/ai-solutions/ai-solutions.page').then(m => m.AiSolutionsPage),
      },
    ],
  },

  // Public marketing site (guests only — avoids clashing with ERP paths like gps-tracking)
  {
    path: '',
    component: WebsiteShellComponent,
    canMatch: [guestCanMatch],
    children: [
      {
        path: '',
        loadComponent: () => import('./modules/website/pages/home/home.page').then(m => m.HomePage),
      },
      {
        path: 'logistics-fleet',
        loadComponent: () =>
          import('./modules/website/pages/logistics-fleet/logistics-fleet.page').then(
            m => m.LogisticsFleetPage,
          ),
      },
      {
        path: 'fleet-management',
        loadComponent: () => import('./modules/website/pages/fleet/fleet.page').then(m => m.FleetPage),
      },
      {
        path: 'gps-tracking',
        loadComponent: () => import('./modules/website/pages/gps/gps.page').then(m => m.GpsPage),
      },
      {
        path: 'vehicle-rental',
        loadComponent: () =>
          import('./modules/website/pages/vehicle-rental/vehicle-rental.page').then(m => m.VehicleRentalPage),
      },
      {
        path: 'transportation-operations',
        loadComponent: () =>
          import('./modules/website/pages/transportation-operations/transportation-operations.page').then(
            m => m.TransportationOperationsPage,
          ),
      },
      {
        path: 'ai-fleet-insights',
        loadComponent: () =>
          import('./modules/website/pages/ai-fleet-insights/ai-fleet-insights.page').then(m => m.AiFleetInsightsPage),
      },
      {
        path: 'fuel-management',
        loadComponent: () => import('./modules/website/pages/fuel/fuel.page').then(m => m.FuelPage),
      },
      {
        path: 'electric-fleet',
        loadComponent: () =>
          import('./modules/website/pages/electric-fleet/electric-fleet.page').then(m => m.ElectricFleetPage),
      },
      {
        path: 'anomaly-detection',
        loadComponent: () =>
          import('./modules/website/pages/anomaly-detection/anomaly-detection.page').then(m => m.AnomalyDetectionPage),
      },
      {
        path: 'document-tracker',
        loadComponent: () =>
          import('./modules/website/pages/document-tracker/document-tracker.page').then(m => m.DocumentTrackerPage),
      },
      {
        path: 'features',
        loadComponent: () => import('./modules/website/pages/features/features.page').then(m => m.FeaturesPage),
      },
      {
        path: 'services',
        loadComponent: () => import('./modules/website/pages/services/services.page').then(m => m.ServicesPage),
      },
      // Guest-only marketing aliases (ERP `/platform` remains auth-protected)
      { path: 'platform', redirectTo: 'features', pathMatch: 'full' },
      { path: 'solutions', redirectTo: 'about', pathMatch: 'full' },
      {
        path: 'about',
        loadComponent: () => import('./modules/website/pages/about/about.page').then(m => m.AboutPage),
      },
      {
        path: 'news',
        loadComponent: () => import('./modules/website/pages/news/news.page').then(m => m.NewsPage),
      },
      {
        path: 'pricing',
        loadComponent: () => import('./modules/website/pages/pricing/pricing.page').then(m => m.PricingPage),
      },
      {
        path: 'contact',
        loadComponent: () => import('./modules/website/pages/contact/contact.page').then(m => m.ContactPage),
      },
      {
        path: 'request-demo',
        loadComponent: () =>
          import('./modules/website/pages/request-demo/request-demo.page').then(m => m.RequestDemoPage),
        data: { intent: 'demo' },
      },
      {
        path: 'fleet-assessment',
        loadComponent: () =>
          import('./modules/website/pages/request-demo/request-demo.page').then(m => m.RequestDemoPage),
        data: { intent: 'assessment' },
      },
      { path: 'request-a-quote', redirectTo: 'request-demo', pathMatch: 'full' },
      { path: 'book-a-demo', redirectTo: 'request-demo', pathMatch: 'full' },
    ],
  },

  // Printable subscription invoices ("PDF" = the browser's Save as PDF): outside the shell, one page each.
  {
    path: 'settings/billing/invoices/:invoiceId',
    canActivate: [authGuard, permissionGuard],
    data: { permissions: ['Tenant.Billing.View'] },
    loadComponent: () =>
      import('./modules/subscriptions/platform/invoice-print.page').then(m => m.SubscriptionInvoicePrintPage),
    title: 'Invoice'
  },
  {
    path: 'platform/subscriptions/:tenantId/invoices/:invoiceId/print',
    canActivate: [authGuard, permissionGuard],
    data: { permissions: ['Platform.Subscriptions.View'] },
    loadComponent: () =>
      import('./modules/subscriptions/platform/invoice-print.page').then(m => m.SubscriptionInvoicePrintPage),
    title: 'Invoice'
  },
  // Print-ready Vehicle Activity Report: a full page of its own (no sidebar), opened in a new tab
  // from History → Export. Declared before the shell so the shell's `gps-tracking` module does
  // not claim the path.
  {
    path: 'gps-tracking/history/report',
    canActivate: [authGuard, permissionGuard],
    data: { permissions: ['GPS.View'] },
    loadComponent: () =>
      import('./modules/gps-tracking/history/vehicle-activity-report/vehicle-activity-report.page')
        .then(m => m.VehicleActivityReportPage),
  },

  // Cargo pages without the ERP sidebar: the scanned code of a printed bilty (it asks to sign in first and
  // then opens the bilty), and the papers. Before the shell, whose `cargo` pages would claim the paths.
  {
    path: 'cargo/q/:code',
    loadComponent: () => import('./features/cargo/bilties/scan.page').then(m => m.CargoScanPage),
    title: 'Bilty'
  },
  {
    path: 'cargo/print',
    canActivate: [authGuard, permissionGuard],
    data: { permissions: ['Cargo.Consignments.View'], modules: ['cargo-clearance'] },
    loadChildren: () => import('./features/cargo/cargo.routes').then(m => m.CARGO_PRINT_ROUTES)
  },

  // Authenticated ERP shell
  {
    path: '',
    component: ShellComponent,
    canActivate: [authGuard],
    // subscriptionAccessGuard: a company with billing-only access reaches only the billing pages.
    canActivateChild: [driverWorkspaceGuard, subscriptionAccessGuard],
    // data.subscriptionModule: GPS and FLEET are sold as a product; without it the locked-module page opens
    // (the API refuses these modules too, see [RequireProduct]).
    children: [
      // Signed-in `/` → dashboard (marketing shell is skipped via guestCanMatch)
      { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
      { path: 'my-trips', loadChildren: () => import('./modules/driver-workspace/driver-workspace.module').then(m => m.DriverWorkspaceModule) },
      {
        path: 'dashboard',
        // A company without GPS & Fleet has its home in TravelNexus or Cargo.
        canActivate: [productHomeGuard, permissionGuard],
        data: { permissions: ['Platform.Dashboard.View'] },
        loadChildren: () => import('./modules/dashboard/dashboard.module').then(m => m.DashboardModule)
      },
      {
        // Before 'fleet', so the fleet screens' Assignments wins over the rest of fleet management.
        path: 'fleet/assignments',
        canActivate: [permissionGuard],
        data: { permissions: ['Vehicle.View'], subscriptionModule: 'FLEET' },
        loadChildren: () => import('./features/fleet-v2/fleet.routes').then(m => m.ASSIGNMENT_ROUTES)
      },
      {
        path: 'fleet',
        canActivate: [permissionGuard],
        data: { permissions: ['Vehicle.View'], subscriptionModule: 'FLEET' },
        loadChildren: () => import('./modules/fleet-management/fleet-management.module').then(m => m.FleetManagementModule)
      },
      {
        path: 'vehicles',
        canActivate: [permissionGuard],
        data: { permissions: ['Vehicle.View'], subscriptionModule: 'FLEET' },
        loadChildren: () => import('./features/fleet-v2/fleet.routes').then(m => m.VEHICLE_ROUTES)
      },
      {
        path: 'drivers',
        canActivate: [permissionGuard],
        data: { permissions: ['Driver.View'], subscriptionModule: 'FLEET' },
        loadChildren: () => import('./features/fleet-v2/fleet.routes').then(m => m.DRIVER_ROUTES)
      },
      {
        path: 'customers',
        canActivate: [permissionGuard],
        data: { permissions: ['Customer.View'] },
        loadChildren: () => import('./modules/customers/customers.module').then(m => m.CustomersModule)
      },
      {
        path: 'routes',
        canActivate: [permissionGuard],
        data: { permissions: ['Route.View'], modules: ['routes'] },
        loadChildren: () => import('./modules/routes/routes.module').then(m => m.RoutesModule)
      },
      {
        path: 'travel',
        canActivate: [permissionGuard],
        data: { permissions: ['Travel.View'], modules: ['travel-agency'] },
        loadChildren: () => import('./features/travel-nexus/travel-nexus.routes').then(m => m.TRAVEL_NEXUS_ROUTES)
      },
      {
        path: 'cargo',
        canActivate: [permissionGuard],
        data: { permissions: ['Cargo.Consignments.View'], modules: ['cargo-clearance'] },
        loadChildren: () => import('./features/cargo/cargo.routes').then(m => m.CARGO_ROUTES)
      },
      {
        path: 'cargo-clearance',
        canActivate: [permissionGuard],
        data: { permissions: ['Cargo.View'], modules: ['cargo-clearance'] },
        loadChildren: () => import('./features/cargo-clearance/cargo-clearance.routes').then(m => m.CARGO_CLEARANCE_ROUTES)
      },
      {
        path: 'rental',
        canActivate: [permissionGuard],
        data: { permissions: ['Rental.View'], modules: ['rental'] },
        loadChildren: () => import('./modules/rental/rental.module').then(m => m.RentalModule)
      },
      {
        path: 'bookings',
        canActivate: [permissionGuard],
        data: { permissions: ['Booking.View'], modules: ['bookings', 'trips'] },
        loadChildren: () => import('./modules/bookings/bookings.module').then(m => m.BookingsModule)
      },
      {
        path: 'trips',
        canActivate: [permissionGuard],
        data: { permissions: ['Trip.View'], modules: ['trips', 'bookings'] },
        loadChildren: () => import('./modules/trips/trips.module').then(m => m.TripsModule)
      },
      {
        path: 'payments',
        canActivate: [permissionGuard],
        data: { permissions: ['Payment.View'] },
        loadChildren: () => import('./modules/payments/payments.module').then(m => m.PaymentsModule)
      },
      {
        path: 'invoices',
        canActivate: [permissionGuard],
        data: { permissions: ['Invoice.View'] },
        loadChildren: () => import('./modules/invoices/invoices.module').then(m => m.InvoicesModule)
      },
      {
        path: 'settlements',
        canActivate: [permissionGuard],
        data: { permissions: ['Settlement.View'] },
        loadChildren: () => import('./modules/settlements/settlements.module').then(m => m.SettlementsModule)
      },
      {
        path: 'driver-wallets',
        canActivate: [permissionGuard],
        data: { permissions: ['DriverWallet.View'], subscriptionModule: 'FLEET' },
        loadChildren: () => import('./modules/driver-wallets/driver-wallets.module').then(m => m.DriverWalletsModule)
      },
      {
        path: 'wallet',
        canActivate: [driverOnlyGuard],
        loadChildren: () => import('./modules/driver-wallet/driver-wallet.module').then(m => m.DriverWalletModule)
      },
      {
        path: 'reports',
        canActivate: [permissionGuard],
        data: { permissions: ['Report.View'] },
        loadChildren: () => import('./modules/reports/reports.module').then(m => m.ReportsModule)
      },
      {
        path: 'gps-tracking',
        canActivate: [permissionGuard],
        // GPS.View for live map/devices; Gps.AlertView for Alerts menu (/gps-tracking/alerts)
        data: { permissions: ['GPS.View', 'Gps.AlertView'], subscriptionModule: 'GPS' },
        loadChildren: () => import('./modules/gps-tracking/gps-tracking.module').then(m => m.GpsTrackingModule)
      },
      {
        path: 'guardian-ai',
        canActivate: [permissionGuard],
        data: { permissions: ['Guardian.View'], subscriptionModule: 'GPS' },
        loadComponent: () => import('./features/guardian-ai/guardian-ai-dashboard.component').then(m => m.GuardianAiDashboardComponent),
        title: 'SheikhGo Guardian AI'
      },
      { path: 'tracking', redirectTo: 'gps-tracking/live', pathMatch: 'full' },
      {
        path: 'driver-allowance-rules',
        canActivate: [permissionGuard],
        data: { permissions: ['Driver.Manage'], subscriptionModule: 'FLEET' },
        loadChildren: () => import('./modules/driver-allowance-rules/driver-allowance-rules.module').then(m => m.DriverAllowanceRulesModule)
      },
      {
        path: 'users',
        canActivate: [permissionGuard],
        data: { permissions: ['Platform.Users.View'] },
        loadChildren: () => import('./modules/users/users.module').then(m => m.UsersModule)
      },
      {
        path: 'platform',
        canActivate: [permissionGuard],
        data: {
          permissions: [
            'Platform.Tenants.View',
            'Platform.Roles.View',
            'Platform.Users.View',
            'Platform.Branches.Manage',
            'Platform.Departments.Manage',
            'Platform.Settings.View',
            'Platform.AuditLogs.View',
            'Platform.Migrations.View',
            'Platform.System.Reset',
            'Platform.Subscriptions.View'
          ]
        },
        loadChildren: () => import('./modules/platform-admin/platform-admin.module').then(m => m.PlatformAdminModule)
      },
      // The company's own plan, balance and invoices. Stays reachable while the account is suspended.
      {
        path: 'settings/billing',
        canActivate: [permissionGuard],
        data: { permissions: ['Tenant.Billing.View'] },
        loadComponent: () =>
          import('./modules/subscriptions/tenant/billing.page').then(m => m.BillingSubscriptionPage),
        title: 'Billing & subscription'
      },
      {
        path: 'account/paused',
        loadComponent: () => import('./modules/subscriptions/tenant/account-pages').then(m => m.AccountPausedPage),
        title: 'Account paused'
      },
      {
        path: 'account/module-locked',
        loadComponent: () => import('./modules/subscriptions/tenant/account-pages').then(m => m.ModuleLockedPage),
        title: 'Not in your plan'
      },
      {
        path: 'settings',
        canActivate: [permissionGuard],
        data: { permissions: ['Platform.Settings.View'] },
        loadChildren: () => import('./modules/settings/settings.module').then(m => m.SettingsModule)
      },
      {
        path: 'fuel-logs',
        canActivate: [permissionGuard],
        data: { permissions: ['Fuel.View'], subscriptionModule: 'FLEET' },
        loadChildren: () => import('./modules/fuel-logs/fuel-logs.module').then(m => m.FuelLogsModule)
      },
      {
        path: 'fuel-management',
        canActivate: [permissionGuard],
        data: { permissions: ['Fuel.View'], subscriptionModule: 'FLEET' },
        loadChildren: () => import('./modules/fuel-management/fuel-management.module').then(m => m.FuelManagementModule)
      },
      { path: 'maintenance', redirectTo: 'fleet/maintenance', pathMatch: 'full' },
      {
        path: 'maintenance/service-records',
        canActivate: [permissionGuard],
        data: { permissions: ['Maintenance.View'], subscriptionModule: 'FLEET' },
        loadChildren: () => import('./modules/maintenance/maintenance.module').then(m => m.MaintenanceModule)
      },
      {
        path: 'audit-logs',
        redirectTo: 'platform/audit-center',
        pathMatch: 'full'
      },
      {
        path: 'notifications',
        canActivate: [permissionGuard],
        data: { permissions: ['Notification.View'] },
        loadChildren: () => import('./modules/notifications/notifications.module').then(m => m.NotificationsModule)
      },
      {
        path: 'whatsapp',
        canActivate: [permissionGuard],
        data: { permissions: ['WhatsApp.View'] },
        loadChildren: () => import('./modules/whatsapp/whatsapp.module').then(m => m.WhatsAppModule)
      },
      {
        path: 'ai',
        canActivate: [permissionGuard],
        data: { permissions: ['Ai.View', 'Ai.Chat'], modules: ['ai'] },
        loadChildren: () => import('./modules/ai/ai.module').then(m => m.AiModule)
      },
      {
        path: 'mcp',
        canActivate: [mcpConsoleGuard, permissionGuard],
        data: { permissions: ['Ai.View', 'Ai.Chat'], modules: ['ai'] },
        loadChildren: () => import('./modules/mcp/mcp.module').then(m => m.McpModule)
      },
      {
        path: 'website',
        canActivate: [permissionGuard],
        data: { permissions: ['Website.View'] },
        loadChildren: () => import('./modules/website-admin/website-admin.module').then(m => m.WebsiteAdminModule)
      },
      { path: 'profile', loadChildren: () => import('./modules/profile/profile.module').then(m => m.ProfileModule) }
    ]
  },
  {
    path: '**',
    component: WebsiteShellComponent,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./modules/website/pages/not-found/not-found.page').then(m => m.NotFoundPage),
      },
    ],
  },
];

@NgModule({
  imports: [
    RouterModule.forRoot(routes, {
      anchorScrolling: 'enabled',
      scrollPositionRestoration: 'enabled',
      scrollOffset: [0, 80],
    }),
    WebsiteShellComponent,
  ],
  exports: [RouterModule]
})
export class AppRoutingModule { }
