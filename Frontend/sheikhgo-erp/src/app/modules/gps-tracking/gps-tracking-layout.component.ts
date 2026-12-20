import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { Subscription, filter } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';

export interface GpsNavItem {
  label: string;
  icon: string;
  route: string;
  /** Optional permission — omit means GPS.View (module gate) is enough. */
  permission?: string;
  /** When true, only platform SUPER_ADMIN sees the item (device Commands). */
  superAdminOnly?: boolean;
}

@Component({
  standalone: false,
  selector: 'app-gps-tracking-layout',
  templateUrl: './gps-tracking-layout.component.html',
  styleUrls: ['./gps-tracking-layout.component.scss']
})
export class GpsTrackingLayoutComponent implements OnInit, OnDestroy {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private sub: Subscription | null = null;

  activeChild = 'live';

  private readonly allNavItems: GpsNavItem[] = [
    { label: 'Live Map', icon: 'my_location', route: 'live' },
    { label: 'Devices', icon: 'sensors', route: 'devices', permission: 'Gps.DeviceManage' },
    { label: 'Alerts', icon: 'notifications_active', route: 'alerts', permission: 'Gps.AlertView' },
    { label: 'SIM SMS & Calls', icon: 'sms', route: 'sim-alerts', permission: 'Gps.AlertView' },
    // The module route also opens for Gps.AlertView alone; geofences need GPS.View like the API does.
    { label: 'Geofences', icon: 'fence', route: 'geofences', permission: 'GPS.View' },
    { label: 'Trips', icon: 'route', route: 'trips' },
    { label: 'Trip Mode', icon: 'settings', route: 'trip-mode', permission: 'Gps.DeviceManage' },
    { label: 'History', icon: 'history', route: 'history' },
    { label: 'Command Center', icon: 'power_settings_new', route: 'commands', permission: 'Gps.CommandView' },
    // Keep scoring next to Analytics so it is not buried at the far end of the scrollable tab strip.
    { label: 'Analytics', icon: 'insights', route: 'analytics' },
    { label: 'Driver Performance', icon: 'speed', route: 'driver-performance' },
    { label: 'Accident Risk', icon: 'health_and_safety', route: 'accident-risk', permission: 'Gps.AlertView' },
    { label: 'Client Links', icon: 'link', route: 'client-tracking-links' }
  ];

  get navItems(): GpsNavItem[] {
    return this.allNavItems.filter(item => {
      if (item.superAdminOnly) return this.auth.hasRole('SUPER_ADMIN');
      return !item.permission || this.auth.hasPermission(item.permission);
    });
  }

  get isAlertsRoute(): boolean {
    return this.activeChild === 'alerts' || this.activeChild === 'sim-alerts';
  }

  get isDriverPerformanceRoute(): boolean {
    return this.activeChild === 'driver-performance';
  }

  get isClientTrackingLinksRoute(): boolean {
    return this.activeChild === 'client-tracking-links';
  }

  get isAccidentRiskRoute(): boolean {
    return this.activeChild === 'accident-risk';
  }

  get isCommandsRoute(): boolean {
    return this.activeChild === 'commands';
  }

  get isHistoryRoute(): boolean {
    return this.activeChild === 'history';
  }

  /** Geofences, its editor and its visits report bring their own header and filters. */
  get isGeofencesRoute(): boolean {
    return this.activeChild === 'geofences';
  }

  /**
   * Company/vehicle scope bar — hidden on Device Commands (no region/scope UI there), on
   * History, whose toolbar has its own vehicle picker bound to the same scope, and on Geofences,
   * which never used it (its pages have their own filters).
   */
  get showScopeFilterBar(): boolean {
    return !this.isCommandsRoute && !this.isHistoryRoute && !this.isGeofencesRoute;
  }

  /** Hide the generic Fleet Tracking header when a page supplies its own hero. */
  get hideModuleHeader(): boolean {
    return (
      this.isAlertsRoute ||
      this.isDriverPerformanceRoute ||
      this.isClientTrackingLinksRoute ||
      this.isAccidentRiskRoute ||
      this.isGeofencesRoute
    );
  }

  ngOnInit(): void {
    this.syncChild(this.router.url);
    this.sub = this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd)
    ).subscribe(e => this.syncChild(e.urlAfterRedirects));
  }

  ngOnDestroy(): void {
    this.sub?.unsubscribe();
  }

  openManageAlertRules(): void {
    void this.router.navigate(['/gps-tracking/alerts'], {
      queryParams: { tab: 'rules' },
      queryParamsHandling: 'merge'
    });
  }

  private syncChild(url: string): void {
    const match = /\/gps-tracking\/([^/?#]+)/.exec(url);
    this.activeChild = match?.[1] ?? 'live';
  }
}
