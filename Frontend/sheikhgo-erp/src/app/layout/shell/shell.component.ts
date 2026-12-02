import { Component, OnInit, OnDestroy, ViewChild, ElementRef, HostListener, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { NavigationEnd, Router } from '@angular/router';
import { Subject, BehaviorSubject, debounceTime, distinctUntilChanged, switchMap, of, Observable, Subscription, map, filter, combineLatest, startWith, tap, finalize, shareReplay, catchError, take } from 'rxjs';
import { MatDialog } from '@angular/material/dialog';
import { AuthService } from '../../core/services/auth.service';
import { NotificationService } from '../../core/services/notification.service';
import { SmartAlertService } from '../../core/services/smart-alert.service';
import { GlobalSearchService, SearchResult } from '../../core/services/global-search.service';
import { EntitlementStore, MODULE_LOCKED_ROUTE, isOpenWhileBlocked } from '../../core/subscription/entitlement.store';
import { moduleOf } from '../../core/subscription/subscription-access.guard';
import { NOT_IN_COMPANY_PLAN_LABEL, isNavGroupNotInPlan } from '../../core/subscription/plan-gated-nav';
import {
  Notification,
  NotificationType,
  NotificationTypeIcons,
  NotificationTypeColors,
  NotificationPriorityLabels
} from '../../core/models/notification.model';
import { HelpDialogComponent } from '../../shared/components/help-dialog/help-dialog.component';
import { LocalTimeContextService, LocalTimeDisplay } from '../../core/services/local-time-context.service';
import { TenantTimeService } from '../../core/services/tenant-time.service';
import { TenantConfigService } from '../../core/services/tenant-config.service';
import { TenantContextService } from '../../core/services/tenant-context.service';
import { MenuService } from '../../core/services/menu.service';
import { LoginResponse } from '../../core/models/auth.model';
import { NavGroup, NavItem, ResolvedMenu } from '../../core/navigation/nav-models';
import { productHome } from '../../core/navigation/product-home';
import {
  defaultExpandedGroupIds,
  groupContainingRoute,
  resolveMenu
} from '../../core/navigation/menu-config';
import { isNavItemActive } from '../../core/navigation/nav-route-active.util';
import { resolveTenantType } from '../../core/navigation/tenant-type';
import { APP_PRODUCT_NAME, APP_PRODUCT_TAGLINE, APP_SIDEBAR_LOGO_PATH } from '../../core/constants/app-brand';
import { environment } from '../../../environments/environment';
import { AiAssistantOpenSoundService } from '../../modules/ai/services/ai-assistant-open-sound.service';
import { AI_ASSISTANT_UI } from '../../modules/ai/shared/ai-assistant-ui.constants';
import { AiDockService } from '../../modules/ai/services/ai-dock.service';

interface NotifMetaRow {
  icon: string;
  label: string;
  value: string;
  critical?: boolean;
}
@Component({
  standalone: false,
  selector: 'app-shell',
  templateUrl: './shell.component.html',
  styleUrls: ['./shell.component.scss']
})
export class ShellComponent implements OnInit, OnDestroy {
  readonly appProductName = APP_PRODUCT_NAME;
  readonly appProductTagline = APP_PRODUCT_TAGLINE;
  readonly appLogoPath = APP_SIDEBAR_LOGO_PATH;
  readonly aiUi = AI_ASSISTANT_UI;
  private readonly sidebarPinnedStorageKey = 'stb_sidebar_pinned';
  private readonly enabledModules$ = new BehaviorSubject<string[]>([]);
  private latestMenu?: ResolvedMenu;
  private readonly tenantContext = inject(TenantContextService);

  /**
   * Selected company ('all', an id, or ''). The routed page is keyed on it, so a company switch
   * destroys and re-creates the open page: every module reloads its data for the new company
   * through its normal ngOnInit, without a browser refresh. Route and query params are kept.
   */
  readonly companyKey$ = this.tenantContext.contextKey$;
  /** Thin bar under the header while the re-created page loads the new company's data. */
  readonly companySyncing$ = this.tenantContext.syncing$;

  menu$!: Observable<ResolvedMenu>;
  currentUser$: AuthService['currentUser$'];
  unreadCount$!: NotificationService['unreadCount'];
  notifications$!: NotificationService['notifications'];
  smartAlertNewCount$!: SmartAlertService['newCount'];
  /** Unread inbox + new Smart Ops alerts for the top-bar bell badge. */
  bellBadgeCount$!: Observable<number>;
  notifPanelOpen = false;
  /** WhatsApp-style SheikhGo AI Assistant slide-over from the floating bubble. */
  aiChatOpen = false;
  private aiDockSub?: Subscription;
  aiAssistantAllowed = false;
  expandedNotifId: number | null = null;
  /** Stable meta rows for the expanded card — never rebuild during change detection. */
  expandedMetaRows: NotifMetaRow[] = [];
  @ViewChild('mainContent') mainContent!: ElementRef<HTMLElement>;

  expandedGroupIds = new Set<string>();

  searchQuery = '';
  searchResults: SearchResult[] = [];
  searchLoading = false;
  showSearchResults = false;
  isSidebarPinned = true;
  isSidebarHovering = false;
  mobileNavOpen = false;
  menuLoading = true;
  menu: ResolvedMenu | null = null;
  readonly skeletonNavRows = [1, 2, 3, 4, 5, 6, 7, 8];
  private searchSubject = new Subject<string>();
  private searchSub?: Subscription;
  private sessionSub?: Subscription;
  private routerSub?: Subscription;
  private menuSub?: Subscription;
  private entitlementSub?: Subscription;

  /** Secondary items that share a route with a primary nav entry. */
  private readonly aliasItemIds = new Set([
    'trips', 'dispatch-board', 'invoices', 'wallets', 'expenses',
    'corporate-accounts', 'passengers', 'vendors',
    'roles-permissions', 'system-configuration'
  ]);
  timeDisplay$: Observable<LocalTimeDisplay>;

  constructor(
    private auth: AuthService,
    private notificationService: NotificationService,
    private smartAlertService: SmartAlertService,
    private globalSearch: GlobalSearchService,
    private localTime: LocalTimeContextService,
    private tenantTime: TenantTimeService,
    private router: Router,
    private dialog: MatDialog,
    private tenantConfig: TenantConfigService,
    private menuService: MenuService,
    private http: HttpClient,
    private entitlements: EntitlementStore,
    private aiAssistantOpenSound: AiAssistantOpenSoundService,
    private aiDock: AiDockService
  ) {
    this.currentUser$ = auth.currentUser$;
    this.unreadCount$ = notificationService.unreadCount;
    this.notifications$ = notificationService.notifications;
    this.smartAlertNewCount$ = smartAlertService.newCount;
    this.bellBadgeCount$ = combineLatest([
      this.unreadCount$.pipe(startWith(0)),
      this.smartAlertNewCount$.pipe(startWith(0))
    ]).pipe(map(([a, b]) => (a || 0) + (b || 0)));
    this.timeDisplay$ = this.localTime.clockDisplay$();

    // /platform/menus/me is fetched once per signed-in user. Branding's enabledModules arriving
    // later, or a token refresh with the same roles, re-resolves the modules already loaded —
    // each of those used to send the request again.
    const menuSource$ = this.currentUser$.pipe(
      map(user => ({ user, request: this.menuRequestKey(user) })),
      distinctUntilChanged((a, b) => a.request.key === b.request.key),
      tap(() => { this.menuLoading = true; }),
      switchMap(({ user, request }) =>
        (request.fetch ? this.menuService.loadMenuModules() : of(null)).pipe(
          map(modules => ({ user, fetched: request.fetch, modules }))
        )),
      shareReplay({ bufferSize: 1, refCount: true })
    );

    this.menu$ = combineLatest([menuSource$, this.enabledModules$]).pipe(
      map(([{ user, fetched, modules }, enabledModules]) => {
        const roles = user?.roles ?? [];
        const tenantType = resolveTenantType(roles);

        if (this.isDriverUser) {
          return resolveMenu({ tenantType, roles, enabledModules });
        }

        if (!user || !fetched) {
          return { groups: [], standaloneItems: [], isDriverLayout: false };
        }

        return this.menuService.resolveMenu(modules, roles, enabledModules);
      }),
      tap(resolved => {
        this.menu = resolved;
        queueMicrotask(() => { this.menuLoading = false; });
      }),
      finalize(() => { queueMicrotask(() => { this.menuLoading = false; }); }),
      shareReplay(1)
    );
  }

  get homeRoute(): string {
    return this.isDriverUser ? '/my-trips' : '/dashboard';
  }

  /** Identity of the menu request: same key = same menu, so no new fetch. */
  private menuRequestKey(user: LoginResponse | null): { key: string; fetch: boolean } {
    if (!user || !this.auth.isLoggedIn()) return { key: 'signed-out', fetch: false };
    const roles = (user.roles ?? []).join(',');
    if (this.auth.isDriverUser()) return { key: `driver|${user.userId ?? user.email ?? ''}|${roles}`, fetch: false };
    const permissions = (user.permissions ?? []).join(',');
    return { key: `user|${user.userId ?? user.email ?? ''}|${roles}|${permissions}`, fetch: true };
  }

  get isDriverUser(): boolean {
    return this.auth.isDriverUser();
  }

  ngOnInit(): void {
    this.isSidebarPinned = this.readSidebarPinnedPreference();

    this.tenantConfig.loadBranding().subscribe(b => {
      if (b?.enabledModules?.length) {
        this.enabledModules$.next(b.enabledModules);
      }
      this.refreshAiAssistantGate(b?.enabledModules ?? []);
      // Company timezone wins over user preference for display clocks.
      this.localTime.setCompanyTimeZone(b?.timeZone);
      // Shared date pipe / GPS screens: company zone, or the platform default when none is set.
      this.tenantTime.setCompanyTimeZone(b?.effectiveTimeZone ?? b?.timeZone);
    });

    // The server says when a company's subscription changed; the banner and locks follow at once.
    this.entitlementSub = this.notificationService.entitlementsChanged.subscribe(() => {
      this.entitlements.refresh().subscribe();
    });

    // SG-06: when the company changes, reload branding (timezone/currency/enabled modules) so the
    // shell menu, timezone clock and subscription banner follow the selected company.
    this.tenantContext.companyChanged$.subscribe(() => {
      this.tenantConfig.loadBranding(true).subscribe(b => {
        if (b?.enabledModules?.length) {
          this.enabledModules$.next(b.enabledModules);
        }
        this.refreshAiAssistantGate(b?.enabledModules ?? []);
        this.localTime.setCompanyTimeZone(b?.timeZone);
        this.tenantTime.setCompanyTimeZone(b?.effectiveTimeZone ?? b?.timeZone);
      });
      this.leavePageOfMissingProduct();
    });

    this.sessionSub = this.auth.currentUser$.subscribe(user => {
      if (user && this.auth.isLoggedIn()) {
        // The route guard has usually loaded it already; sign-out clears the cache, so a new
        // login still fetches. Real changes arrive through entitlementsChanged above.
        // Operations alerts are fleet alerts: a company without Fleet has none, and the API refuses the call.
        this.entitlements.ensureLoaded().subscribe(() => {
          if (this.entitlements.companyHasModule('FLEET')) this.smartAlertService.refresh();
        });
        queueMicrotask(() => {
          this.notificationService.startPolling(120000);
          void this.notificationService.requestBrowserPermission();
          this.loadUserTimeZonePreference();
          this.refreshAiAssistantGate(this.enabledModules$.value);
        });
      } else {
        this.entitlements.clear();
        this.notificationService.reset();
        this.localTime.setUserTimeZone(null);
        this.aiAssistantAllowed = false;
        this.closeAiChat();
      }
    });

    this.menuSub = this.menu$.subscribe(menu => {
      this.latestMenu = menu;
      this.expandedGroupIds = defaultExpandedGroupIds(menu);
      this.ensureActiveGroupExpanded(menu);
    });

    this.routerSub = this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd)
    ).subscribe(() => {
      this.closeMobileNav();
      if (this.latestMenu) {
        this.ensureActiveGroupExpanded(this.latestMenu);
      }
      // Full AI pages already host chat — close the float panel to avoid double UI.
      if (this.isAiRoute(this.router.url)) {
        this.closeAiChat();
      }
      this.mainContent?.nativeElement?.scrollTo({ top: 0, behavior: 'instant' });
    });

    this.initSearch();

    // One source of truth for the docked AI panel, so any screen can open it (AiDockService.ask).
    this.aiDockSub = this.aiDock.isOpen$.subscribe(open => {
      if (open && (!this.aiAssistantAllowed || this.isAiRoute(this.router.url))) {
        if (this.isAiRoute(this.router.url)) this.aiDock.close();
        return;
      }
      if (open && !this.aiChatOpen) {
        this.closeNotifPanel();
        this.aiAssistantOpenSound.notifyAssistantOpened();
      }
      this.aiChatOpen = open;
    });
  }

  ngOnDestroy(): void {
    this.aiDockSub?.unsubscribe();
    this.sessionSub?.unsubscribe();
    this.searchSub?.unsubscribe();
    this.routerSub?.unsubscribe();
    this.menuSub?.unsubscribe();
    this.entitlementSub?.unsubscribe();
    this.notificationService.reset();
  }

  /**
   * The open page is kept on a company switch and its guards do not run again. When the new company does not
   * have the product the page belongs to, it gets that company's home, or the locked-module page.
   */
  private leavePageOfMissingProduct(): void {
    this.entitlements.ensureLoaded().pipe(take(1)).subscribe(entitlements => {
      if (!entitlements || this.isDriverUser) return;
      const url = this.router.url;
      if (url.split(/[?#]/)[0] === '/dashboard') {
        const home = productHome(entitlements.modules, code => this.auth.hasPermission(code));
        if (home) void this.router.navigateByUrl(home);
        return;
      }
      const module = moduleOf(this.router.routerState.snapshot.root);
      if (module && !this.entitlements.companyHasModule(module) && !isOpenWhileBlocked(url)) {
        void this.router.navigate([MODULE_LOCKED_ROUTE], { queryParams: { module, from: url } });
      }
    });
  }

  private ensureActiveGroupExpanded(menu: ResolvedMenu): void {
    const groupId = groupContainingRoute(menu, this.router.url);
    if (groupId) {
      this.expandedGroupIds = new Set([...this.expandedGroupIds, groupId]);
      this.scrollActiveGroupIntoView();
    }
  }

  private scrollActiveGroupIntoView(): void {
    setTimeout(() => {
      const el = document.querySelector('.stb-rail-nav .stb-nav-group.is-active');
      el?.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
    }, 60);
  }

  private initSearch(): void {
    this.searchSub = this.searchSubject.pipe(
      debounceTime(250),
      distinctUntilChanged(),
      switchMap(query => {
        const trimmed = (query ?? '').trim();
        if (trimmed.length < 2) {
          this.searchLoading = false;
          this.searchResults = [];
          this.showSearchResults = false;
          return of([] as SearchResult[]);
        }

        // Show module hits immediately while entity APIs load
        const quickModules = this.globalSearch.searchModules(trimmed, this.menu ?? this.latestMenu);
        this.searchResults = quickModules;
        this.showSearchResults = true;
        this.searchLoading = true;

        return this.globalSearch.search(trimmed, { menu: this.menu ?? this.latestMenu }).pipe(
          catchError(() => of(quickModules)),
          finalize(() => { this.searchLoading = false; })
        );
      })
    ).subscribe(results => {
      this.searchResults = results;
      this.showSearchResults = this.searchQuery.trim().length >= 2;
    });
  }

  onSearchInput(query: string): void {
    this.searchQuery = query;
    this.searchSubject.next(query);
  }

  onSearchEnter(): void {
    const q = this.searchQuery.trim();
    if (q.length < 2) return;

    if (this.searchResults.length > 0) {
      this.navigateToResult(this.searchResults[0]);
      return;
    }

    // If still loading, wait briefly for results then navigate
    if (this.searchLoading) {
      this.globalSearch.search(q, { menu: this.menu ?? this.latestMenu }).subscribe(results => {
        if (results.length) this.navigateToResult(results[0]);
      });
    }
  }

  onSearchFocus(): void {
    if (this.searchQuery.trim().length >= 2) {
      this.showSearchResults = true;
    }
  }

  onSearchBlur(): void {
    setTimeout(() => {
      this.showSearchResults = false;
    }, 200);
  }

  get sidebarExpanded(): boolean {
    return this.isSidebarPinned || this.isSidebarHovering || this.mobileNavOpen;
  }

  toggleMobileNav(): void {
    this.mobileNavOpen = !this.mobileNavOpen;
    if (this.mobileNavOpen) {
      this.isSidebarHovering = true;
    } else if (!this.isSidebarPinned) {
      this.isSidebarHovering = false;
    }
  }

  closeMobileNav(): void {
    if (!this.mobileNavOpen) return;
    this.mobileNavOpen = false;
    if (!this.isSidebarPinned) {
      this.isSidebarHovering = false;
    }
  }

  onSidebarEnter(): void {
    if (this.isMobileViewport()) return;
    this.isSidebarHovering = true;
  }

  onSidebarLeave(): void {
    if (this.isMobileViewport() || this.mobileNavOpen) return;
    this.isSidebarHovering = false;
  }

  private isMobileViewport(): boolean {
    return typeof window !== 'undefined' && window.matchMedia('(max-width: 767px)').matches;
  }

  /** Tablet / compact: default collapsed so maps/content keep horizontal room. */
  private isCompactViewport(): boolean {
    return typeof window !== 'undefined'
      && window.matchMedia('(min-width: 768px) and (max-width: 1199px)').matches;
  }

  toggleSidebarPin(event?: Event): void {
    event?.preventDefault();
    event?.stopPropagation();
    this.isSidebarPinned = !this.isSidebarPinned;
    // Collapse immediately on unpin (do not wait for mouseleave / hover).
    this.isSidebarHovering = this.isSidebarPinned;
    localStorage.setItem(this.sidebarPinnedStorageKey, String(this.isSidebarPinned));
  }

  private readSidebarPinnedPreference(): boolean {
    const stored = localStorage.getItem(this.sidebarPinnedStorageKey);
    if (stored === null) {
      // Desktop (>=1200): pinned/expanded. Tablet: compact by default.
      return !this.isCompactViewport() && !this.isMobileViewport();
    }
    return stored === 'true';
  }

  /** Flatten visible leaf items for icon-only collapsed rail. */
  collapsedLeafItems(menu: ResolvedMenu): NavItem[] {
    if (menu.isDriverLayout) {
      return menu.standaloneItems;
    }
    const seen = new Set<string>();
    const leaves: NavItem[] = [];
    for (const group of menu.groups) {
      for (const item of group.items) {
        if (seen.has(item.id)) continue;
        seen.add(item.id);
        leaves.push(item);
      }
    }
    return leaves;
  }

  onNavLinkClick(): void {
    this.closeMobileNav();
  }

  /**
   * Navigate sidebar leaves via segment commands (not `navigate([fullPath])`),
   * so `/gps-tracking/driver-performance` resolves as two segments.
   * Modifier/middle-clicks keep default `<a routerLink>` behaviour (new tab).
   */
  navigateNavItem(item: NavItem, event?: Event): void {
    if (event instanceof MouseEvent && (event.metaKey || event.ctrlKey || event.shiftKey || event.button === 1)) {
      this.closeMobileNav();
      return;
    }
    event?.preventDefault();
    if (!item?.route) return;
    void this.router.navigate(this.routeCommands(item.route), {
      queryParams: item.queryParams
    });
    this.closeMobileNav();
  }

  /** `/gps-tracking/driver-performance` → `['/gps-tracking', 'driver-performance']` */
  private routeCommands(route: string): string[] {
    const path = (route || '').split('?')[0];
    const segments = path.split('/').filter(Boolean);
    if (!segments.length) return ['/'];
    return ['/' + segments[0], ...segments.slice(1)];
  }

  isGroupExpanded(groupId: string): boolean {
    return this.expandedGroupIds.has(groupId);
  }

  toggleGroup(group: NavGroup, event: Event): void {
    event.preventDefault();
    event.stopPropagation();

    const navigateToPrimary = (): void => {
      const primary = group.items.find(item => !this.aliasItemIds.has(item.id)) ?? group.items[0];
      if (!primary?.route) return;
      void this.router.navigate(this.routeCommands(primary.route), {
        queryParams: primary.queryParams
      });
      this.closeMobileNav();
    };

    if (!this.sidebarExpanded) {
      this.isSidebarHovering = true;
      this.expandedGroupIds = new Set([...this.expandedGroupIds, group.id]);
      navigateToPrimary();
      return;
    }

    const next = new Set(this.expandedGroupIds);
    const expanding = !next.has(group.id);
    if (expanding) {
      next.add(group.id);
    } else {
      next.delete(group.id);
    }
    this.expandedGroupIds = next;
    if (expanding) {
      const target = (event.currentTarget as HTMLElement | null)?.closest('.stb-nav-group');
      setTimeout(() => target?.scrollIntoView({ block: 'nearest', behavior: 'smooth' }), 40);
    }
  }

  isItemActive(item: NavItem): boolean {
    const tree = this.router.parseUrl(this.router.url);
    const path = tree.root.children['primary']?.segments.map(s => s.path).join('/') ?? '';
    const normalizedPath = '/' + path;
    const queryParams: Record<string, string | undefined> = { ...tree.queryParams };

    const candidates = this.latestMenu
      ? [
          ...this.latestMenu.groups.flatMap(g => g.items),
          ...this.latestMenu.standaloneItems
        ]
      : [];

    return isNavItemActive(
      item,
      normalizedPath,
      queryParams,
      candidates,
      this.aliasItemIds
    );
  }

  isGroupActive(group: NavGroup): boolean {
    return group.items.some(item => this.isItemActive(item));
  }

  readonly notInPlanLabel = NOT_IN_COMPANY_PLAN_LABEL;

  /**
   * SheikhGo staff see every module of every company. A group the selected company's plan does
   * not include gets a lock, so it no longer looks like the ones that open. Company users never
   * get here: the menu the API builds for them leaves such a group out.
   */
  isGroupNotInPlan(group: NavGroup): boolean {
    return this.entitlements.isPlatformStaff()
      && isNavGroupNotInPlan(group, code => this.entitlements.companyHasModule(code));
  }

  /** Id of the lock's spoken text, referenced by the group button's aria-describedby. */
  groupLockId(group: NavGroup): string {
    return `stb-group-lock-${group.id}`;
  }

  navigateToResult(result: SearchResult): void {
    this.showSearchResults = false;
    this.searchQuery = '';
    this.searchResults = [];
    void this.router.navigate(this.routeCommands(result.route), {
      queryParams: result.queryParams ?? undefined
    });
  }

  getResultTypeLabel(type: string): string {
    const labels: Record<string, string> = {
      module: 'Page',
      booking: 'Booking',
      vehicle: 'Vehicle',
      driver: 'Driver',
      customer: 'Customer',
      route: 'Route',
      payment: 'Payment',
      fuel_log: 'Fuel Log',
      maintenance: 'Maintenance'
    };
    return labels[type] || type;
  }

  trackById(_i: number, item: { id: string }): string { return item.id; }
  trackByGroupId(_i: number, group: NavGroup): string { return group.id; }
  trackByNotifId(_i: number, n: Notification): number { return n.id; }

  /** The "Logout" menu item: the user's own choice, so the remembered sign-in email goes too. */
  logout(): void { this.auth.signOut(); }

  goToProfile(): void {
    this.router.navigate(['/profile']);
  }

  goToSettings(): void {
    this.router.navigate(['/profile'], { queryParams: { tab: 'settings' } });
  }

  initials(fullName?: string | null): string {
    if (!fullName) return '?';
    return fullName.split(' ').map(p => p[0]).slice(0, 2).join('').toUpperCase();
  }

  getNotifIcon(type: NotificationType): string {
    return NotificationTypeIcons[type] ?? 'notifications';
  }

  getNotifColor(type: NotificationType): string {
    return NotificationTypeColors[type] ?? '#64748B';
  }

  /** Floating bubble: AI module on + permission/admin, and not already on /ai. */
  get isGpsHistoryRoute(): boolean {
    return this.router.url.split('?')[0].replace(/\/$/, '').endsWith('/gps-tracking/history');
  }

  get showAiAssistantFab(): boolean {
    if (!this.aiAssistantAllowed || this.aiChatOpen) return false;
    if (this.isDriverUser) return false;
    // The history workspace already has the AI launcher in the top bar; keep its map and timeline clear.
    if (this.isGpsHistoryRoute) return false;
    return !this.isAiRoute(this.router.url);
  }

  openAiChat(event?: Event): void {
    event?.stopPropagation();
    this.aiDock.open();
  }

  closeAiChat(): void {
    if (this.aiChatOpen || this.aiDock.isOpen) this.aiDock.close();
    this.aiChatOpen = false;
  }

  openAiChatFullPage(): void {
    this.closeAiChat();
    void this.router.navigate(['/ai']);
  }

  /** Header chip: visible wherever the docked assistant is allowed (not on /ai, which hosts it). */
  get showAiAssistantChip(): boolean {
    return this.aiAssistantAllowed && !this.isDriverUser && !this.isAiRoute(this.router.url);
  }

  /** ⌘J / Ctrl+J toggles the docked assistant from anywhere in the ERP. */
  @HostListener('document:keydown', ['$event'])
  onAiShortcut(event: KeyboardEvent): void {
    if (!(event.metaKey || event.ctrlKey) || event.altKey || event.shiftKey) return;
    if ((event.key || '').toLowerCase() !== 'j') return;
    if (!this.showAiAssistantChip) return;
    event.preventDefault();
    if (this.aiChatOpen) this.closeAiChat();
    else this.aiDock.open();
  }

  get aiShortcutLabel(): string {
    return typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform || navigator.userAgent)
      ? '⌘ J'
      : 'Ctrl J';
  }

  private refreshAiAssistantGate(enabledModules: string[]): void {
    this.aiAssistantAllowed = this.menuService.canAccessAiAssistant(enabledModules);
    if (!this.aiAssistantAllowed) {
      this.closeAiChat();
    }
  }

  private isAiRoute(url: string): boolean {
    const path = (url || '').split('?')[0];
    return path === '/ai' || path.startsWith('/ai/');
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.aiChatOpen) {
      this.closeAiChat();
      return;
    }
    if (this.notifPanelOpen) {
      this.closeNotifPanel();
    }
  }

  toggleNotifPanel(event?: Event): void {
    event?.stopPropagation();
    if (this.notifPanelOpen) {
      this.closeNotifPanel();
      return;
    }
    this.closeAiChat();
    this.notifPanelOpen = true;
    this.notifications$.pipe(take(1)).subscribe(list => {
      const first = list.find(n => !n.isRead) ?? list[0];
      if (first) {
        this.expandNotif(first);
      } else {
        this.expandedNotifId = null;
        this.expandedMetaRows = [];
      }
    });
  }

  closeNotifPanel(): void {
    this.notifPanelOpen = false;
  }

  expandNotif(n: Notification): void {
    this.expandedNotifId = n.id;
    // Compute once on expand. Calling notifMeta() from the template returned a new
    // array every CD cycle; *ngFor then tore down/recreated mat-icons → main-thread freeze.
    this.expandedMetaRows = this.buildNotifMeta(n);
  }

  trackByMetaLabel(_i: number, row: NotifMetaRow): string {
    return row.label;
  }

  displayTitle(n: Notification): string {
    return this.previewMessage(n.title) || n.title || 'Notification';
  }

  channelLabel(channel?: string | null): string {
    if (!channel) return '';
    if (channel === 'InApp') return 'In-App';
    if (channel === 'Sms') return 'SMS';
    return channel;
  }

  priorityLabel(n: Notification): string {
    return NotificationPriorityLabels[n.priority ?? 2] ?? 'Normal';
  }

  priorityBadgeClass(n: Notification): string {
    switch (n.priority ?? 2) {
      case 1: return 'notif-badge--low';
      case 3: return 'notif-badge--high';
      case 4: return 'notif-badge--critical';
      default: return 'notif-badge--normal';
    }
  }

  private buildNotifMeta(n: Notification): NotifMetaRow[] {
    const rows: NotifMetaRow[] = [];
    const plain = this.previewMessage(n.message);
    const pick = (label: string, icon: string) => {
      const re = new RegExp(`${label}\\s*[:\\-]\\s*(.+)`, 'i');
      const m = plain.match(re);
      if (m?.[1]) {
        rows.push({ icon, label, value: m[1].split(/[.|•]/)[0].trim() });
      }
    };
    pick('Vehicle', 'directions_car');
    pick('Driver', 'person');
    pick('Location', 'place');
    pick('Address', 'place');

    rows.push({
      icon: 'schedule',
      label: 'Time',
      value: new Date(n.createdAt).toLocaleString(undefined, {
        year: 'numeric', month: 'long', day: 'numeric',
        hour: 'numeric', minute: '2-digit'
      })
    });

    const priority = this.priorityLabel(n);
    rows.push({
      icon: 'flag',
      label: 'Priority',
      value: priority,
      critical: (n.priority ?? 2) >= 4
    });

    return rows;
  }

  markAsRead(n: Notification, event: Event): void {
    event.stopPropagation();
    if (!n.isRead) {
      this.notificationService.markAsRead([n.id]).subscribe();
    }
  }

  markAllAsRead(): void {
    this.notificationService.markAllAsRead().subscribe();
  }

  openNotificationCenter(event: Event): void {
    event.stopPropagation();
    void this.router.navigate(['/notifications']);
  }

  viewNotificationDetails(n: Notification, event: Event): void {
    event.stopPropagation();
    this.closeNotifPanel();
    if (!n.isRead) {
      this.notificationService.markAsRead([n.id]).subscribe();
    }
    void this.router.navigate(['/notifications'], { queryParams: { id: n.id } });
  }

  onNotificationClick(n: Notification): void {
    this.expandNotif(n);
    if (!n.isRead) {
      this.notificationService.markAsRead([n.id]).subscribe();
    }
  }

  previewMessage(message?: string | null): string {
    if (!message) return '';
    const plain = message
      .replace(/<[^>]+>/g, ' ')
      .replace(/\{\{\s*[\w.]+\s*\}\}/g, ' ')
      .replace(/&nbsp;/gi, ' ')
      .replace(/&amp;/gi, '&')
      .replace(/&lt;/gi, '<')
      .replace(/&gt;/gi, '>')
      .replace(/\s+/g, ' ')
      .trim();
    return plain;
  }

  formatTimeAgo(dateStr: string): string {
    const date = new Date(dateStr);
    const now = new Date();
    const diffMs = now.getTime() - date.getTime();
    const diffMins = Math.floor(diffMs / 60000);
    const diffHours = Math.floor(diffMins / 60);
    const diffDays = Math.floor(diffHours / 24);

    if (diffMins < 1) return 'Just now';
    if (diffMins < 60) return `${diffMins}m ago`;
    if (diffHours < 24) return `${diffHours}h ago`;
    if (diffDays < 7) return `${diffDays}d ago`;
    return date.toLocaleDateString();
  }

  openHelp(): void {
    this.closeMobileNav();
    this.dialog.open(HelpDialogComponent, {
      width: '96vw',
      maxWidth: '1240px',
      maxHeight: '90vh',
      panelClass: 'stb-help-dialog-panel',
      autoFocus: 'dialog'
    });
  }

  localTimeTooltip(t: LocalTimeDisplay): string {
    return [t.timeZoneId, t.dateLine, t.offsetAndAbbr].filter(Boolean).join(' · ');
  }

  /** User profile timezone is a fallback when the company has no TenantBranding.TimeZone. */
  private loadUserTimeZonePreference(): void {
    this.http
      .get<{ timeZone?: string | null }>(`${environment.apiUrl}/users/profile`)
      .pipe(take(1), catchError(() => of(null)))
      .subscribe(profile => this.localTime.setUserTimeZone(profile?.timeZone));
  }
}
