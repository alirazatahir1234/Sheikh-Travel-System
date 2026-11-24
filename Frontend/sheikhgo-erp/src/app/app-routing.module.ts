import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { ShellComponent } from './layout/shell/shell.component';
import { authGuard } from './core/guards/auth.guard';
import { driverOnlyGuard, driverWorkspaceGuard } from './core/guards/driver-workspace.guard';
import { permissionGuard } from './core/guards/permission.guard';
import { guestCanMatch } from './core/guards/guest.guard';
import { WebsiteShellComponent } from './modules/website/website-shell.component';

const routes: Routes = [
  { path: 'auth', loadChildren: () => import('./modules/auth/auth.module').then(m => m.AuthModule) },
  { path: 'login', redirectTo: 'auth/login', pathMatch: 'full' },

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
        path: 'features',
        loadComponent: () => import('./modules/website/pages/features/features.page').then(m => m.FeaturesPage),
      },
      {
        path: 'nexus',
        loadComponent: () => import('./modules/website/pages/services/services.page').then(m => m.ServicesPage),
      },
      {
        path: 'services/:slug',
        loadComponent: () =>
          import('./modules/website/pages/service-detail/service-detail.page').then(m => m.ServiceDetailPage),
      },
      {
        path: 'services',
        loadComponent: () =>
          import('./modules/website/pages/corporate-directory/corporate-directory.page').then(
            m => m.CorporateDirectoryPageComponent,
          ),
        data: { directory: 'services' },
      },
      {
        path: 'products/sheikhgo-nexus',
        redirectTo: 'nexus',
        pathMatch: 'full',
      },
      {
        path: 'products',
        loadComponent: () =>
          import('./modules/website/pages/corporate-directory/corporate-directory.page').then(
            m => m.CorporateDirectoryPageComponent,
          ),
        data: { directory: 'products' },
      },
      {
        path: 'industries',
        loadComponent: () =>
          import('./modules/website/pages/corporate-directory/corporate-directory.page').then(
            m => m.CorporateDirectoryPageComponent,
          ),
        data: { directory: 'industries' },
      },
      {
        path: 'portfolio',
        loadComponent: () =>
          import('./modules/website/pages/corporate-directory/corporate-directory.page').then(
            m => m.CorporateDirectoryPageComponent,
          ),
        data: { directory: 'portfolio' },
      },
      // Guest-only marketing aliases (ERP `/platform` remains auth-protected)
      { path: 'platform', redirectTo: 'features', pathMatch: 'full' },
      { path: 'solutions', redirectTo: 'about', pathMatch: 'full' },
      {
        path: 'about',
        loadComponent: () => import('./modules/website/pages/about/about.page').then(m => m.AboutPage),
      },
      {
        path: 'insights',
        loadComponent: () => import('./modules/website/pages/news/news.page').then(m => m.NewsPage),
      },
      { path: 'news', redirectTo: 'insights', pathMatch: 'full' },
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
      {
        path: 'request-a-quote',
        loadComponent: () => import('./modules/website/pages/contact/contact.page').then(m => m.ContactPage),
        data: { intent: 'quote' },
      },
      { path: 'book-a-demo', redirectTo: 'request-demo', pathMatch: 'full' },
    ],
  },

  // Authenticated ERP shell
  {
    path: '',
    component: ShellComponent,
    canActivate: [authGuard],
    canActivateChild: [driverWorkspaceGuard],
    children: [
      // Signed-in `/` → dashboard (marketing shell is skipped via guestCanMatch)
      { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
      { path: 'my-trips', loadChildren: () => import('./modules/driver-workspace/driver-workspace.module').then(m => m.DriverWorkspaceModule) },
      {
        path: 'dashboard',
        canActivate: [permissionGuard],
        data: { permissions: ['Platform.Dashboard.View'] },
        loadChildren: () => import('./modules/dashboard/dashboard.module').then(m => m.DashboardModule)
      },
      {
        path: 'fleet',
        canActivate: [permissionGuard],
        data: { permissions: ['Vehicle.View'] },
        loadChildren: () => import('./modules/fleet-management/fleet-management.module').then(m => m.FleetManagementModule)
      },
      {
        path: 'vehicles',
        canActivate: [permissionGuard],
        data: { permissions: ['Vehicle.View'] },
        loadChildren: () => import('./modules/vehicles/vehicles.module').then(m => m.VehiclesModule)
      },
      {
        path: 'drivers',
        canActivate: [permissionGuard],
        data: { permissions: ['Driver.View'] },
        loadChildren: () => import('./modules/drivers/drivers.module').then(m => m.DriversModule)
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
        data: { permissions: ['DriverWallet.View'] },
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
        data: { permissions: ['GPS.View', 'Gps.AlertView'] },
        loadChildren: () => import('./modules/gps-tracking/gps-tracking.module').then(m => m.GpsTrackingModule)
      },
      { path: 'tracking', redirectTo: 'gps-tracking/live', pathMatch: 'full' },
      {
        path: 'driver-allowance-rules',
        canActivate: [permissionGuard],
        data: { permissions: ['Driver.Manage'] },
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
            'Platform.System.Reset'
          ]
        },
        loadChildren: () => import('./modules/platform-admin/platform-admin.module').then(m => m.PlatformAdminModule)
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
        data: { permissions: ['Fuel.View'] },
        loadChildren: () => import('./modules/fuel-logs/fuel-logs.module').then(m => m.FuelLogsModule)
      },
      { path: 'maintenance', redirectTo: 'fleet/maintenance', pathMatch: 'full' },
      {
        path: 'maintenance/service-records',
        canActivate: [permissionGuard],
        data: { permissions: ['Maintenance.View'] },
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
        canActivate: [permissionGuard],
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
  { path: '**', redirectTo: '' }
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
