import { Component, OnDestroy, OnInit } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { Subscription, of } from 'rxjs';
import { catchError, debounceTime, finalize } from 'rxjs/operators';
import { GpsTrackingService } from '../../../core/services/gps-tracking.service';
import { AuthService } from '../../../core/services/auth.service';
import { NotificationService } from '../../../core/services/notification.service';
import {
  CommandAutomation,
  CommandAutomationRun,
  CommandChannels,
  CommandSchedule,
  SaveCommandAutomation
} from '../../../core/models/gps-command-jobs.model';
import {
  AUTOMATION_ALERT_TYPES,
  CRITICAL_COMMANDS,
  NOT_AUTOMATABLE,
  NOT_SCHEDULABLE,
  WEEKDAYS,
  alertTypeLabel,
  describeAction,
  describeSchedule,
  describeTrigger,
  plannedSendCount
} from './command-jobs.util';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import {
  BulkSendResult,
  CommandActivityItem,
  CommandActivityPage,
  CommandCenterSettings,
  CommandDevice,
  CommandRiskLevel,
  Geofence,
  SupportedCommand
} from '../../../core/models/gps-tracking.model';

/** One command as the Command Center shows it: plain name, risk group, what it needs. */
export interface CommandOption {
  type: string;
  label: string;
  hint: string;
  icon: string;
  risk: CommandRiskLevel;
  permission: string;
  needs?: 'cutoff' | 'relay';
  fields?: AttributeField[];
}

interface AttributeField {
  key: string;
  label: string;
  placeholder: string;
}

type Tab = 'console' | 'activity' | 'approvals' | 'bulk' | 'automations' | 'settings';
type BulkWhen = 'now' | 'once' | 'daily' | 'weekly';
type RosterFilter = 'all' | 'online' | 'offline' | 'immobilised' | 'waiting';

interface SafetyCheck {
  label: string;
  ok: boolean;
  detail: string;
}

const COMMANDS: CommandOption[] = [
  // Safe — read-only or harmless
  { type: 'positionSingle', label: 'Locate now', hint: 'Ask the tracker for its position right away', icon: 'my_location', risk: 'Safe', permission: 'Gps.CommandPositionRequest' },
  { type: 'status', label: 'Device status', hint: 'Battery, GPS, ignition and network', icon: 'monitor_heart', risk: 'Safe', permission: 'Gps.CommandSend' },
  { type: 'check', label: 'Full check', hint: 'Complete device snapshot', icon: 'fact_check', risk: 'Safe', permission: 'Gps.CommandSend' },
  { type: 'gprsset', label: 'Network snapshot', hint: 'APN and server the tracker uses', icon: 'cell_tower', risk: 'Safe', permission: 'Gps.CommandSend' },
  { type: 'apn', label: 'Read APN', hint: 'Current mobile-data APN', icon: 'settings_ethernet', risk: 'Safe', permission: 'Gps.CommandSend' },
  { type: 'version', label: 'Firmware version', hint: 'Tracker firmware', icon: 'info', risk: 'Safe', permission: 'Gps.CommandSend' },
  { type: 'iccid', label: 'SIM ICCID', hint: 'SIM card serial', icon: 'sim_card', risk: 'Safe', permission: 'Gps.CommandSend' },
  { type: 'imsi', label: 'SIM IMSI', hint: 'SIM subscriber id', icon: 'pin', risk: 'Safe', permission: 'Gps.CommandSend' },
  { type: 'param', label: 'Parameters', hint: 'Configured tracker parameters', icon: 'tune', risk: 'Safe', permission: 'Gps.CommandSend' },
  { type: 'battery', label: 'Battery', hint: 'Backup battery level', icon: 'battery_std', risk: 'Safe', permission: 'Gps.CommandSend' },
  { type: 'signal', label: 'Signal', hint: 'GSM signal strength', icon: 'signal_cellular_alt', risk: 'Safe', permission: 'Gps.CommandSend' },
  { type: 'buzzer', label: 'Sound buzzer', hint: 'Alert the driver in the cabin', icon: 'campaign', risk: 'Safe', permission: 'Gps.CommandBuzzer' },
  // Caution — changes the device or the vehicle, reversible
  { type: 'engineResume', label: 'Restore engine', hint: 'Let the vehicle start again', icon: 'power', risk: 'Caution', permission: 'Gps.CommandEngineCutoff', needs: 'cutoff' },
  { type: 'restart', label: 'Restart tracker', hint: 'Reboot the device (goes offline briefly)', icon: 'restart_alt', risk: 'Caution', permission: 'Gps.CommandRestart' },
  { type: 'server', label: 'Server settings', hint: 'Read where the tracker reports to', icon: 'dns', risk: 'Caution', permission: 'Gps.CommandSend' },
  { type: 'heartbeat', label: 'Report interval', hint: 'How often the tracker checks in', icon: 'timer', risk: 'Caution', permission: 'Gps.CommandSend',
    fields: [{ key: 'interval', label: 'Interval (seconds)', placeholder: '60' }] },
  { type: 'timezone', label: 'Time zone', hint: 'Device clock offset', icon: 'schedule', risk: 'Caution', permission: 'Gps.CommandSend',
    fields: [{ key: 'timezone', label: 'Time zone', placeholder: '+5' }] },
  { type: 'custom', label: 'Custom command', hint: 'Raw command text — advanced', icon: 'terminal', risk: 'Caution', permission: 'Gps.CommandSend',
    fields: [{ key: 'data', label: 'Command text', placeholder: 'e.g. STATUS#' }] },
  { type: 'customSms', label: 'Custom SMS', hint: 'Raw SMS to the tracker SIM', icon: 'sms', risk: 'Caution', permission: 'Gps.CommandCustomSms',
    fields: [{ key: 'phone', label: 'Tracker SIM number', placeholder: '+92…' }, { key: 'message', label: 'SMS text', placeholder: 'Raw command text' }] },
  // Critical — can stop a vehicle
  { type: 'engineStop', label: 'Immobilise', hint: 'Stop the engine from starting', icon: 'power_off', risk: 'Critical', permission: 'Gps.CommandEngineCutoff', needs: 'cutoff' },
  { type: 'relayOn', label: 'Relay on', hint: 'Switch the connected output on', icon: 'toggle_on', risk: 'Critical', permission: 'Gps.CommandRelay', needs: 'relay' },
  { type: 'relayOff', label: 'Relay off', hint: 'Switch the connected output off', icon: 'toggle_off', risk: 'Critical', permission: 'Gps.CommandRelay', needs: 'relay' },
];

const STATUS_LABELS: Record<string, string> = {
  PendingApproval: 'Awaiting approval',
  armed: 'Armed',
  pending: 'Queued',
  sent: 'Sent',
  acknowledged: 'Confirmed',
  failed: 'Failed',
  timeout: 'No reply',
  cancelled: 'Cancelled',
  expired: 'Expired',
  not_configured: 'Not delivered'
};

const OPEN_STATUSES = ['PendingApproval', 'armed', 'pending'];
const DEFAULT_SETTINGS: CommandCenterSettings = {
  engineCutoffMaxSpeedKmh: 10,
  maxPositionAgeMinutes: 10,
  requireApprovalForCritical: true,
  criticalExpiryMinutes: 10,
  armedMaxMinutes: 120,
  approvalTimeoutMinutes: 60
};

@Component({
  standalone: false,
  selector: 'app-gps-commands',
  templateUrl: './gps-commands.component.html',
  styleUrls: ['./gps-commands.component.scss']
})
export class GpsCommandsComponent implements OnInit, OnDestroy {
  readonly commands = COMMANDS;
  readonly riskGroups: { risk: CommandRiskLevel; title: string; caption: string }[] = [
    { risk: 'Safe', title: 'Information', caption: 'Read-only — nothing changes on the vehicle' },
    { risk: 'Caution', title: 'Device & engine', caption: 'Changes the tracker or lets the vehicle start' },
    { risk: 'Critical', title: 'Stop the vehicle', caption: 'Checked against speed and position; may need a second person' }
  ];
  readonly reasons = ['Vehicle theft', 'Unauthorised driver', 'Police request', 'Non-payment / contract', 'Maintenance', 'Device troubleshooting', 'Customer request', 'Other'];
  readonly activityStatuses = ['PendingApproval', 'armed', 'pending', 'sent', 'acknowledged', 'failed', 'timeout', 'expired', 'cancelled', 'not_configured'];
  readonly rosterFilters: { key: RosterFilter; label: string }[] = [
    { key: 'all', label: 'All' },
    { key: 'online', label: 'Online' },
    { key: 'offline', label: 'Offline' },
    { key: 'immobilised', label: 'Immobilised' },
    { key: 'waiting', label: 'Waiting' }
  ];

  tab: Tab = 'console';

  // Roster
  devices: CommandDevice[] = [];
  devicesLoading = true;
  devicesError: string | null = null;
  devicesForbidden = false;
  rosterFilter: RosterFilter = 'all';
  rosterSearch = '';
  selectedId: number | null = null;
  supported: Record<string, SupportedCommand> = {};

  // Console — this vehicle's recent commands
  vehicleActivity: CommandActivityItem[] = [];
  vehicleActivityLoading = false;

  // Send dialog
  dialog: CommandOption | null = null;
  dialogReason = '';
  dialogNote = '';
  dialogConfirmText = '';
  dialogAttrs: Record<string, string> = {};
  sending = false;

  // Activity tab
  activity: CommandActivityPage | null = null;
  activityLoading = false;
  activityError: string | null = null;
  activityStatus = '';
  activityCommandType = '';
  activityDeviceId: number | null = null;
  activityFrom = '';
  activityTo = '';
  activityPage = 1;
  readonly activityPageSize = 25;
  drawer: CommandActivityItem | null = null;

  // Approvals
  approvals: CommandActivityItem[] = [];
  approvalsLoading = false;
  pendingApprovalCount = 0;

  // Bulk
  bulkSelected = new Set<number>();
  bulkSearch = '';
  bulkCommandType = 'positionSingle';
  bulkReason = '';
  bulkNote = '';
  bulkAttrs: Record<string, string> = {};
  bulkSending = false;
  bulkResult: BulkSendResult | null = null;
  bulkConfirm = false;

  // Bulk → "When" (design step 3) and the schedules list
  readonly weekdays = WEEKDAYS;
  bulkWhen: BulkWhen = 'now';
  bulkOnceAt = '';
  bulkTime = '03:00';
  bulkDays = new Set<number>([1, 2, 3, 4, 5]);
  bulkScheduleName = '';
  bulkAllVehicles = false;
  schedules: CommandSchedule[] = [];
  schedulesLoading = false;
  scheduleBusy: number | null = null;

  // Automations
  readonly alertTypes = AUTOMATION_ALERT_TYPES;
  automations: CommandAutomation[] = [];
  automationsLoading = false;
  automationsError: string | null = null;
  autoEditor: (SaveCommandAutomation & { id: number | null }) | null = null;
  autoSaving = false;
  autoBusy: number | null = null;
  autoRunsFor: CommandAutomation | null = null;
  autoRuns: CommandAutomationRun[] = [];
  autoRunsLoading = false;
  geofences: Geofence[] = [];

  // Delivery channels (header)
  channels: CommandChannels | null = null;

  // Settings
  settings: CommandCenterSettings = { ...DEFAULT_SETTINGS };
  settingsDraft: CommandCenterSettings = { ...DEFAULT_SETTINGS };
  settingsSaving = false;

  now = Date.now();
  private timers: ReturnType<typeof setInterval>[] = [];
  private deepLinkCommand: string | null = null;
  private deepLinkVehicleId: number | null = null;
  private deepLinkNote: string | null = null;
  private liveSub?: Subscription;

  constructor(
    private gps: GpsTrackingService,
    private auth: AuthService,
    private toast: UiToastService,
    private route: ActivatedRoute,
    private router: Router,
    private notifications: NotificationService
  ) {}

  ngOnInit(): void {
    const params = this.route.snapshot.queryParamMap;
    const deepDevice = Number(params.get('deviceId')) || null;
    this.deepLinkVehicleId = Number(params.get('vehicleId')) || null;
    this.deepLinkCommand = params.get('command');
    this.deepLinkNote = params.get('note');
    const tabParam = params.get('tab') as Tab | null;
    if (tabParam && this.canSeeTab(tabParam)) this.tab = tabParam;

    this.loadSettings();
    this.loadDevices(deepDevice);
    this.loadApprovalCount();
    if (this.tab === 'activity') this.loadActivity();
    if (this.tab === 'approvals') this.loadApprovals();
    if (this.tab === 'bulk') this.loadSchedules();
    if (this.tab === 'automations') this.loadAutomations();
    this.gps.getCommandChannels().pipe(catchError(() => of(null))).subscribe(c => { this.channels = c; });

    // The server says when a command changed (SignalR); polling stays as a slow fallback.
    this.liveSub = this.notifications.commandUpdated.pipe(debounceTime(800)).subscribe(() => this.refreshTick());
    this.timers.push(setInterval(() => this.refreshTick(), 60_000));
    this.timers.push(setInterval(() => { this.now = Date.now(); }, 10_000));
  }

  ngOnDestroy(): void {
    this.timers.forEach(t => clearInterval(t));
    this.liveSub?.unsubscribe();
  }

  private refreshTick(): void {
    this.loadDevices(null, true);
    this.loadApprovalCount();
    if (this.tab === 'console' && this.selectedId) this.loadVehicleActivity(true);
    if (this.tab === 'activity' && !this.drawer) this.loadActivity(true);
    if (this.tab === 'approvals') this.loadApprovals(true);
    if (this.tab === 'bulk') this.loadSchedules(true);
  }

  // ── Permissions & tabs ──────────────────────────────────────────────────
  can(permission: string): boolean {
    return this.auth.hasPermission(permission);
  }

  canSeeTab(tab: Tab): boolean {
    switch (tab) {
      case 'approvals': return this.can('Gps.CommandApprove');
      case 'bulk': return this.can('Gps.CommandSend') || this.can('Gps.CommandSchedule');
      default: return true;
    }
  }

  setTab(tab: Tab): void {
    if (!this.canSeeTab(tab)) return;
    this.tab = tab;
    this.router.navigate([], { relativeTo: this.route, queryParams: { tab }, queryParamsHandling: 'merge', replaceUrl: true });
    if (tab === 'activity') this.loadActivity();
    if (tab === 'approvals') this.loadApprovals();
    if (tab === 'console' && this.selectedId) this.loadVehicleActivity();
    if (tab === 'settings') this.settingsDraft = { ...this.settings };
    if (tab === 'bulk') this.loadSchedules();
    if (tab === 'automations') this.loadAutomations();
  }

  // ── Roster ──────────────────────────────────────────────────────────────
  loadDevices(selectId: number | null = null, silent = false): void {
    if (!silent) this.devicesLoading = true;
    this.gps.getCommandDevices().pipe(finalize(() => { this.devicesLoading = false; })).subscribe({
      next: list => {
        this.devicesError = null;
        this.devicesForbidden = false;
        this.devices = (list || []).filter(d => d.isActive);
        // Deep link by vehicle (live map, alerts, vehicle page): open that vehicle's tracker.
        if (this.deepLinkVehicleId) {
          const byVehicle = this.devices.find(d => d.vehicleId === this.deepLinkVehicleId);
          this.deepLinkVehicleId = null;
          if (byVehicle) selectId = byVehicle.id;
          else this.toast.warning('This vehicle has no active tracker for commands.');
        }
        const wanted = selectId ?? this.selectedId;
        if (wanted && this.devices.some(d => d.id === wanted)) {
          if (this.selectedId !== wanted) this.select(wanted);
        } else if (this.devices.length && !this.devices.some(d => d.id === this.selectedId)) {
          this.selectedId = null;
          this.select(this.devices[0].id);
        }
        if (this.deepLinkCommand) this.applyDeepLink();
      },
      error: err => {
        if (silent) return;
        this.devicesForbidden = err?.status === 403;
        this.devicesError = this.devicesForbidden
          ? 'Your role cannot see trackers for commands. Ask an administrator for the "View device commands" permission.'
          : this.errorText(err, 'Could not load vehicles. Check your connection and try again.');
      }
    });
  }

  get rosterCounts(): Record<RosterFilter, number> {
    const d = this.devices;
    return {
      all: d.length,
      online: d.filter(x => x.isOnline).length,
      offline: d.filter(x => !x.isOnline).length,
      immobilised: d.filter(x => x.engineState === 'Immobilised').length,
      waiting: d.filter(x => x.openCommandCount > 0).length
    };
  }

  get filteredDevices(): CommandDevice[] {
    const q = this.rosterSearch.trim().toLowerCase();
    return this.devices.filter(d => {
      switch (this.rosterFilter) {
        case 'online': if (!d.isOnline) return false; break;
        case 'offline': if (d.isOnline) return false; break;
        case 'immobilised': if (d.engineState !== 'Immobilised') return false; break;
        case 'waiting': if (d.openCommandCount === 0) return false; break;
      }
      if (!q) return true;
      return [d.vehicleName, d.plateNumber, d.driverName, d.name, d.uniqueId, d.simNumber, d.model]
        .filter(Boolean).join(' ').toLowerCase().includes(q);
    });
  }

  get selected(): CommandDevice | undefined {
    return this.devices.find(d => d.id === this.selectedId);
  }

  select(id: number): void {
    if (this.selectedId === id) return;
    this.selectedId = id;
    this.vehicleActivity = [];
    this.supported = {};
    this.gps.getSupportedCommands(id).pipe(catchError(() => of([] as SupportedCommand[]))).subscribe(list => {
      if (this.selectedId !== id) return;
      const map: Record<string, SupportedCommand> = {};
      (list || []).forEach(s => { map[s.type] = s; });
      this.supported = map;
    });
    this.loadVehicleActivity();
  }

  vehicleTitle(d: CommandDevice | undefined): string {
    if (!d) return '';
    return d.vehicleName || d.plateNumber || d.name || d.uniqueId;
  }

  engineLabel(state: string): string {
    switch (state) {
      case 'Immobilised': return 'Immobilised';
      case 'Armed': return 'Cut-off armed';
      case 'AwaitingApproval': return 'Cut-off awaiting approval';
      case 'Sending': return 'Cut-off sending';
      default: return 'Engine enabled';
    }
  }

  engineClass(state: string): string {
    switch (state) {
      case 'Immobilised': return 'st-red';
      case 'Armed': case 'AwaitingApproval': case 'Sending': return 'st-amber';
      default: return 'st-green';
    }
  }

  ageMs(iso?: string | null): number | null {
    if (!iso) return null;
    const t = Date.parse(iso);
    return Number.isNaN(t) ? null : Math.max(0, this.now - t);
  }

  ago(iso?: string | null): string {
    const ms = this.ageMs(iso);
    if (ms === null) return 'never';
    const s = Math.floor(ms / 1000);
    if (s < 60) return `${s}s ago`;
    const m = Math.floor(s / 60);
    if (m < 60) return `${m} min ago`;
    const h = Math.floor(m / 60);
    if (h < 24) return `${h} h ${m % 60} min ago`;
    return `${Math.floor(h / 24)} d ago`;
  }

  until(iso?: string | null): string {
    if (!iso) return '';
    const ms = Date.parse(iso) - this.now;
    if (Number.isNaN(ms)) return '';
    if (ms <= 0) return 'expiring';
    const m = Math.ceil(ms / 60000);
    return m < 60 ? `${m} min left` : `${Math.floor(m / 60)} h ${m % 60} min left`;
  }

  // ── Commands on the selected vehicle ────────────────────────────────────
  commandsFor(risk: CommandRiskLevel): CommandOption[] {
    return this.commands.filter(c => c.risk === risk && this.can(c.permission));
  }

  unavailableReason(c: CommandOption, d: CommandDevice | undefined = this.selected): string | null {
    if (!d) return 'Choose a vehicle';
    if (!this.can(c.permission)) return 'You do not have permission for this command';
    if (c.needs === 'cutoff' && !d.supportsEngineCutoff) return 'This tracker is not wired for engine cut-off';
    if (c.needs === 'relay' && !d.supportsRelay) return 'This tracker has no relay output';
    const s = this.supported[c.type];
    if (s && !s.available) return s.reason || 'Not supported by this tracker model';
    return null;
  }

  open(c: CommandOption): void {
    const why = this.unavailableReason(c);
    if (why) { this.toast.warning(why); return; }
    this.dialog = c;
    this.dialogReason = c.risk === 'Safe' ? 'Device troubleshooting' : '';
    this.dialogNote = '';
    this.dialogConfirmText = '';
    this.dialogAttrs = {};
  }

  closeDialog(): void {
    if (this.sending) return;
    this.dialog = null;
  }

  /** Pre-send checks shown on critical commands. The server checks again and has the final say. */
  get safetyChecks(): SafetyCheck[] {
    const d = this.selected;
    if (!d) return [];
    const s = this.settings;
    const age = this.ageMs(d.lastPositionAt);
    const fresh = age !== null && age <= s.maxPositionAgeMinutes * 60000;
    const speed = d.lastSpeed ?? null;
    const slow = speed !== null && speed < s.engineCutoffMaxSpeedKmh;
    return [
      { label: 'Tracker online', ok: d.isOnline, detail: d.isOnline ? `Seen ${this.ago(d.lastSeenAt)}` : `Last seen ${this.ago(d.lastSeenAt)} — sends when it reconnects` },
      { label: 'Fresh position', ok: fresh, detail: fresh ? `Fix ${this.ago(d.lastPositionAt)}` : `Fix ${this.ago(d.lastPositionAt)} — older than ${s.maxPositionAgeMinutes} min` },
      { label: `Below ${s.engineCutoffMaxSpeedKmh} km/h`, ok: slow, detail: speed === null ? 'Speed unknown' : `${Math.round(speed)} km/h now` }
    ];
  }

  get willArm(): boolean {
    return this.dialog?.risk === 'Critical' && this.safetyChecks.slice(1).some(c => !c.ok);
  }

  get needsSecondPerson(): boolean {
    return this.dialog?.risk === 'Critical' && this.settings.requireApprovalForCritical && !this.can('Platform.Gps.Approve');
  }

  get confirmPhrase(): string {
    const d = this.selected;
    return (d?.plateNumber || d?.vehicleName || d?.name || '').trim();
  }

  canSubmit(): boolean {
    const c = this.dialog;
    if (!c || !this.selected || this.sending) return false;
    if (c.risk !== 'Safe' && !this.dialogReason) return false;
    if (this.dialogReason === 'Other' && !this.dialogNote.trim()) return false;
    for (const f of c.fields ?? []) if (!(this.dialogAttrs[f.key] || '').trim()) return false;
    if (c.risk === 'Critical' && this.confirmPhrase
      && this.dialogConfirmText.trim().toLowerCase() !== this.confirmPhrase.toLowerCase()) return false;
    return true;
  }

  submit(): void {
    const c = this.dialog;
    const d = this.selected;
    if (!c || !d || !this.canSubmit()) return;
    this.sending = true;
    const attributes = c.fields?.length
      ? Object.fromEntries(c.fields.map(f => [f.key, (this.dialogAttrs[f.key] || '').trim()]))
      : undefined;
    this.gps.sendCommandWithResult({
      gpsDeviceId: d.id,
      commandType: c.type,
      reason: this.dialogReason || undefined,
      note: this.dialogNote.trim() || undefined,
      source: 'console',
      attributes
    }).pipe(finalize(() => { this.sending = false; })).subscribe({
      next: res => {
        const msg = res.message || `${c.label} submitted`;
        if (/^armed|approval/i.test(msg)) this.toast.info(msg, c.label, 6000);
        else this.toast.success(msg, c.label);
        this.dialog = null;
        this.loadVehicleActivity();
        this.loadDevices(null, true);
        this.loadApprovalCount();
      },
      error: err => this.toast.error(this.errorText(err, `${c.label} could not be sent`), c.label)
    });
  }

  private applyDeepLink(): void {
    const key = this.deepLinkCommand;
    this.deepLinkCommand = null;
    if (!key) return;
    const c = this.commands.find(x => x.type === key);
    if (!c) { this.toast.warning(`Unknown command "${key}".`); return; }
    this.tab = 'console';
    const note = this.deepLinkNote;
    this.deepLinkNote = null;
    // Wait for the supported-commands lookup of the selected vehicle.
    setTimeout(() => {
      this.open(c);
      // From an alert: the alert is the reason.
      if (note && this.dialog === c) {
        this.dialogReason = 'Other';
        this.dialogNote = note.slice(0, 500);
      }
    }, 400);
  }

  loadVehicleActivity(silent = false): void {
    const id = this.selectedId;
    if (!id) return;
    if (!silent) this.vehicleActivityLoading = true;
    this.gps.getCommandActivity({ gpsDeviceId: id, page: 1, pageSize: 15 })
      .pipe(finalize(() => { this.vehicleActivityLoading = false; }))
      .subscribe({
        next: page => { if (this.selectedId === id) this.vehicleActivity = page?.items ?? []; },
        error: () => { if (!silent) this.vehicleActivity = []; }
      });
  }

  // ── Row actions (all tabs) ──────────────────────────────────────────────
  statusLabel(s: string): string { return STATUS_LABELS[s] ?? s; }

  statusClass(s: string): string {
    switch (s) {
      case 'PendingApproval': return 'b-purple';
      case 'armed': return 'b-amber';
      case 'pending': return 'b-blue';
      case 'sent': case 'acknowledged': return 'b-green';
      case 'failed': case 'timeout': return 'b-red';
      default: return 'b-gray';
    }
  }

  riskClass(r: string): string {
    return r === 'Critical' ? 'r-critical' : r === 'Caution' ? 'r-caution' : 'r-safe';
  }

  isOpen(item: CommandActivityItem): boolean { return OPEN_STATUSES.includes(item.status); }

  isMine(item: CommandActivityItem): boolean {
    const me = this.auth.getCurrentUser()?.userId;
    return me != null && item.requestedBy === String(me);
  }

  canCancel(item: CommandActivityItem): boolean { return this.isOpen(item) && this.can('Gps.CommandCancel'); }
  canRetry(item: CommandActivityItem): boolean { return (item.status === 'failed' || item.status === 'timeout') && this.can('Gps.CommandRetry'); }
  canDecide(item: CommandActivityItem): boolean { return item.status === 'PendingApproval' && this.can('Gps.CommandApprove'); }

  cancel(item: CommandActivityItem, ev?: Event): void {
    ev?.stopPropagation();
    if (!confirm(`Cancel "${item.label}" for ${item.vehicleName || item.deviceName}?`)) return;
    this.gps.cancelCommand(item.id, 'Cancelled in Command Center').subscribe({
      next: () => { this.toast.success('Command cancelled'); this.afterAction(); },
      error: err => this.toast.error(this.errorText(err, 'Cancel failed'))
    });
  }

  retry(item: CommandActivityItem, ev?: Event): void {
    ev?.stopPropagation();
    if (!confirm(`Send "${item.label}" again to ${item.vehicleName || item.deviceName}?`)) return;
    this.gps.retryCommand(item.id).subscribe({
      next: () => { this.toast.success('Sent again'); this.afterAction(); },
      error: err => this.toast.error(this.errorText(err, 'Retry failed'))
    });
  }

  decide(item: CommandActivityItem, approve: boolean, ev?: Event): void {
    ev?.stopPropagation();
    if (approve && this.isMine(item)) {
      this.toast.warning('You requested this command, so someone else must approve it.');
      return;
    }
    const verb = approve ? 'Approve and send' : 'Reject';
    if (!confirm(`${verb} "${item.label}" for ${item.vehicleName || item.deviceName}?`)) return;
    this.gps.approveCommand(item.id, approve, approve ? undefined : 'Rejected in Command Center').subscribe({
      next: () => { this.toast.success(approve ? 'Approved' : 'Rejected'); this.afterAction(); },
      error: err => this.toast.error(this.errorText(err, approve ? 'Approve failed' : 'Reject failed'))
    });
  }

  private afterAction(): void {
    this.drawer = null;
    this.loadDevices(null, true);
    this.loadApprovalCount();
    if (this.tab === 'console') this.loadVehicleActivity(true);
    if (this.tab === 'activity') this.loadActivity(true);
    if (this.tab === 'approvals') this.loadApprovals(true);
  }

  openDrawer(item: CommandActivityItem): void { this.drawer = item; }
  closeDrawer(): void { this.drawer = null; }

  // ── Activity tab ────────────────────────────────────────────────────────
  loadActivity(silent = false): void {
    if (!silent) this.activityLoading = true;
    this.gps.getCommandActivity({
      gpsDeviceId: this.activityDeviceId,
      status: this.activityStatus || null,
      commandType: this.activityCommandType || null,
      from: this.activityFrom ? new Date(this.activityFrom + 'T00:00:00').toISOString() : null,
      to: this.activityTo ? new Date(this.activityTo + 'T23:59:59').toISOString() : null,
      page: this.activityPage,
      pageSize: this.activityPageSize
    }).pipe(finalize(() => { this.activityLoading = false; })).subscribe({
      next: page => { this.activity = page; this.activityError = null; },
      error: err => { if (!silent) this.activityError = this.errorText(err, 'Could not load command activity.'); }
    });
  }

  setActivityStatus(s: string): void {
    this.activityStatus = this.activityStatus === s ? '' : s;
    this.activityPage = 1;
    this.loadActivity();
  }

  applyActivityFilters(): void {
    this.activityPage = 1;
    this.loadActivity();
  }

  resetActivityFilters(): void {
    this.activityStatus = '';
    this.activityCommandType = '';
    this.activityDeviceId = null;
    this.activityFrom = '';
    this.activityTo = '';
    this.activityPage = 1;
    this.loadActivity();
  }

  countFor(s: string): number { return this.activity?.statusCounts?.[s] ?? 0; }

  get activityTotalAll(): number {
    const c = this.activity?.statusCounts ?? {};
    return Object.values(c).reduce((a, b) => a + b, 0);
  }

  get activityPages(): number {
    return this.activity ? Math.max(1, Math.ceil(this.activity.totalCount / this.activityPageSize)) : 1;
  }

  goPage(p: number): void {
    if (p < 1 || p > this.activityPages) return;
    this.activityPage = p;
    this.loadActivity();
  }

  exportCsv(): void {
    const rows = this.activity?.items ?? [];
    if (!rows.length) return;
    const head = ['Requested (UTC)', 'Vehicle', 'Plate', 'Command', 'Risk', 'Status', 'Reason', 'Note', 'Requested by', 'Approved by', 'Source', 'Error', 'Reply'];
    const esc = (v: unknown) => `"${String(v ?? '').replace(/"/g, '""')}"`;
    const lines = rows.map(r => [r.requestedAt, r.vehicleName || r.deviceName, r.plateNumber, r.label, r.risk,
      this.statusLabel(r.status), r.reason, r.note, r.requestedByName || r.requestedBy, r.approvedByName || r.approvedBy,
      r.source, r.errorMessage, r.lastResponse].map(esc).join(','));
    const blob = new Blob([[head.join(','), ...lines].join('\n')], { type: 'text/csv;charset=utf-8' });
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `command-activity-${new Date().toISOString().slice(0, 10)}.csv`;
    a.click();
    URL.revokeObjectURL(a.href);
  }

  // ── Approvals tab ───────────────────────────────────────────────────────
  loadApprovals(silent = false): void {
    if (!this.can('Gps.CommandApprove')) return;
    if (!silent) this.approvalsLoading = true;
    this.gps.getCommandActivity({ status: 'PendingApproval', page: 1, pageSize: 100 })
      .pipe(finalize(() => { this.approvalsLoading = false; }))
      .subscribe({
        next: page => { this.approvals = page?.items ?? []; this.pendingApprovalCount = page?.totalCount ?? 0; },
        error: () => { if (!silent) this.approvals = []; }
      });
  }

  private loadApprovalCount(): void {
    if (!this.can('Gps.CommandApprove')) return;
    this.gps.getCommandActivity({ status: 'PendingApproval', page: 1, pageSize: 10 })
      .pipe(catchError(() => of(null)))
      .subscribe(page => { if (page) this.pendingApprovalCount = page.totalCount; });
  }

  // ── Bulk tab ────────────────────────────────────────────────────────────
  get bulkCommands(): CommandOption[] {
    const platform = this.can('Platform.Gps.BulkExecute');
    const scheduling = this.bulkWhen !== 'now';
    return this.commands.filter(c => this.can(c.permission)
      && (scheduling ? !NOT_SCHEDULABLE.has(c.type) : (platform || c.risk !== 'Critical')));
  }

  get canSchedule(): boolean { return this.can('Gps.CommandSchedule'); }

  setBulkWhen(when: BulkWhen): void {
    if (when !== 'now' && !this.canSchedule) return;
    this.bulkWhen = when;
    this.bulkConfirm = false;
    if (!this.bulkCommands.some(c => c.type === this.bulkCommandType)) {
      this.bulkCommandType = this.bulkCommands[0]?.type ?? 'status';
      this.onBulkCommandChange();
    }
  }

  toggleBulkDay(day: number): void {
    if (this.bulkDays.has(day)) this.bulkDays.delete(day); else this.bulkDays.add(day);
  }

  get bulkCommand(): CommandOption | undefined {
    return this.commands.find(c => c.type === this.bulkCommandType);
  }

  get bulkDevices(): CommandDevice[] {
    const q = this.bulkSearch.trim().toLowerCase();
    return this.devices.filter(d => !q || [d.vehicleName, d.plateNumber, d.name, d.uniqueId, d.driverName]
      .filter(Boolean).join(' ').toLowerCase().includes(q));
  }

  bulkEligible(d: CommandDevice): boolean {
    const c = this.bulkCommand;
    if (!c) return false;
    if (c.needs === 'cutoff' && !d.supportsEngineCutoff) return false;
    if (c.needs === 'relay' && !d.supportsRelay) return false;
    return true;
  }

  onBulkCommandChange(): void {
    this.bulkAttrs = {};
    this.bulkConfirm = false;
    this.bulkResult = null;
  }

  toggleBulk(d: CommandDevice): void {
    if (this.bulkSelected.has(d.id)) this.bulkSelected.delete(d.id);
    else if (this.bulkSelected.size < 200) this.bulkSelected.add(d.id);
    else this.toast.warning('A bulk send is limited to 200 vehicles.');
    this.bulkConfirm = false;
  }

  bulkSelectVisible(onlineOnly: boolean): void {
    for (const d of this.bulkDevices) {
      if (this.bulkSelected.size >= 200) break;
      if (this.bulkEligible(d) && (!onlineOnly || d.isOnline)) this.bulkSelected.add(d.id);
    }
    this.bulkConfirm = false;
  }

  bulkClear(): void { this.bulkSelected.clear(); this.bulkConfirm = false; }

  get bulkEligibleSelected(): number {
    return this.devices.filter(d => this.bulkSelected.has(d.id) && this.bulkEligible(d)).length;
  }

  bulkCanSend(): boolean {
    const c = this.bulkCommand;
    if (!c || this.bulkSending) return false;
    for (const f of c.fields ?? []) if (!(this.bulkAttrs[f.key] || '').trim()) return false;
    if (this.bulkWhen !== 'now') {
      if (!this.bulkScheduleName.trim()) return false;
      if (!this.bulkAllVehicles && this.bulkEligibleSelected === 0) return false;
      if (this.bulkWhen === 'once' && !this.bulkOnceAt) return false;
      if (this.bulkWhen !== 'once' && !this.bulkTime) return false;
      if (this.bulkWhen === 'weekly' && this.bulkDays.size === 0) return false;
      return true;
    }
    if (this.bulkEligibleSelected === 0) return false;
    if (c.risk !== 'Safe' && !this.bulkReason) return false;
    return true;
  }

  bulkSend(): void {
    const c = this.bulkCommand;
    if (!c || !this.bulkCanSend()) return;
    if (this.bulkWhen !== 'now') { this.saveSchedule(c); return; }
    if (!this.bulkConfirm) { this.bulkConfirm = true; return; }
    const ids = this.devices.filter(d => this.bulkSelected.has(d.id) && this.bulkEligible(d)).map(d => d.id);
    this.bulkSending = true;
    this.bulkResult = null;
    this.gps.bulkSendCommand({
      gpsDeviceIds: ids,
      commandType: c.type,
      reason: this.bulkReason || undefined,
      note: this.bulkNote.trim() || undefined,
      attributes: c.fields?.length
        ? Object.fromEntries(c.fields.map(f => [f.key, (this.bulkAttrs[f.key] || '').trim()]))
        : undefined
    }).pipe(finalize(() => { this.bulkSending = false; this.bulkConfirm = false; })).subscribe({
      next: res => {
        this.bulkResult = res;
        this.toast.success(`${res.accepted} of ${res.requested} vehicles accepted ${c.label}.`);
        this.loadDevices(null, true);
      },
      error: err => this.toast.error(this.errorText(err, 'Bulk send failed'))
    });
  }

  private saveSchedule(c: CommandOption): void {
    const ids = this.devices.filter(d => this.bulkSelected.has(d.id) && this.bulkEligible(d)).map(d => d.id);
    this.bulkSending = true;
    this.gps.saveCommandSchedule(null, {
      name: this.bulkScheduleName.trim(),
      commandType: c.type,
      attributes: c.fields?.length
        ? Object.fromEntries(c.fields.map(f => [f.key, (this.bulkAttrs[f.key] || '').trim()]))
        : null,
      target: this.bulkAllVehicles ? 'All' : 'Devices',
      deviceIds: this.bulkAllVehicles ? null : ids,
      recurrence: this.bulkWhen === 'once' ? 'Once' : this.bulkWhen === 'daily' ? 'Daily' : 'Weekly',
      onceAtLocal: this.bulkWhen === 'once' ? this.bulkOnceAt : null,
      timeOfDay: this.bulkWhen === 'once' ? null : this.bulkTime,
      days: this.bulkWhen === 'weekly' ? [...this.bulkDays] : null,
      reason: this.bulkReason || null
    }).pipe(finalize(() => { this.bulkSending = false; })).subscribe({
      next: saved => {
        this.toast.success(`Schedule "${saved.name}" saved — ${describeSchedule(saved)}.`);
        this.bulkScheduleName = '';
        this.loadSchedules();
      },
      error: err => this.toast.error(this.errorText(err, 'The schedule could not be saved'))
    });
  }

  // ── Schedules list ──────────────────────────────────────────────────────
  scheduleText(s: CommandSchedule): string { return describeSchedule(s); }

  loadSchedules(silent = false): void {
    if (!silent) this.schedulesLoading = true;
    this.gps.getCommandSchedules().pipe(finalize(() => { this.schedulesLoading = false; })).subscribe({
      next: list => { this.schedules = list ?? []; },
      error: () => { if (!silent) this.schedules = []; }
    });
  }

  toggleSchedule(s: CommandSchedule): void {
    this.scheduleBusy = s.id;
    this.gps.setCommandScheduleEnabled(s.id, !s.isEnabled).pipe(finalize(() => { this.scheduleBusy = null; })).subscribe({
      next: () => { this.toast.success(s.isEnabled ? 'Schedule paused' : 'Schedule resumed'); this.loadSchedules(true); },
      error: err => this.toast.error(this.errorText(err, 'Could not change the schedule'))
    });
  }

  runScheduleNow(s: CommandSchedule): void {
    if (!confirm(`Send "${s.commandLabel}" to ${s.vehicleCount} vehicle(s) now?`)) return;
    this.scheduleBusy = s.id;
    this.gps.runCommandScheduleNow(s.id).pipe(finalize(() => { this.scheduleBusy = null; })).subscribe({
      next: res => { this.toast.success(`${res.accepted} of ${res.requested} vehicles accepted the command.`); this.loadSchedules(true); },
      error: err => this.toast.error(this.errorText(err, 'Run now failed'))
    });
  }

  deleteSchedule(s: CommandSchedule): void {
    if (!confirm(`Delete the schedule "${s.name}"? Commands it already sent stay in Activity.`)) return;
    this.scheduleBusy = s.id;
    this.gps.deleteCommandSchedule(s.id).pipe(finalize(() => { this.scheduleBusy = null; })).subscribe({
      next: () => { this.toast.success('Schedule deleted'); this.loadSchedules(true); },
      error: err => this.toast.error(this.errorText(err, 'Could not delete the schedule'))
    });
  }

  // ── Automations ─────────────────────────────────────────────────────────
  get canAutomate(): boolean { return this.can('Gps.CommandAutomate'); }
  get automationCommands(): CommandOption[] {
    return this.commands.filter(c => this.can(c.permission) && !NOT_AUTOMATABLE.has(c.type));
  }
  alertLabel(type: string): string { return alertTypeLabel(type); }
  triggerText(a: CommandAutomation): string { return describeTrigger(a); }
  actionText(a: CommandAutomation): string { return describeAction(a); }

  loadAutomations(silent = false): void {
    if (!silent) this.automationsLoading = true;
    this.gps.getCommandAutomations().pipe(finalize(() => { this.automationsLoading = false; })).subscribe({
      next: list => { this.automations = list ?? []; this.automationsError = null; },
      error: err => { if (!silent) this.automationsError = this.errorText(err, 'Could not load automations.'); }
    });
  }

  newAutomation(): void {
    this.loadGeofences();
    this.autoEditor = {
      id: null, name: '', trigger: 'Alert', alertTypes: ['geofence_exit'], geofenceId: null,
      windowStart: '23:00', windowEnd: '05:00', offlineHours: null, rentalGraceHours: 24, branchId: null,
      commandType: 'positionSingle', repeatEveryMinutes: 2, repeatForMinutes: 30, notifySupervisors: true, reason: null
    };
  }

  editAutomation(a: CommandAutomation): void {
    this.loadGeofences();
    this.autoEditor = {
      id: a.id, name: a.name, trigger: a.trigger, alertTypes: [...a.alertTypes], geofenceId: a.geofenceId ?? null,
      windowStart: a.windowStart ?? null, windowEnd: a.windowEnd ?? null, offlineHours: a.offlineHours ?? null,
      rentalGraceHours: a.rentalGraceHours, branchId: a.branchId ?? null, commandType: a.commandType,
      repeatEveryMinutes: a.repeatEveryMinutes ?? null, repeatForMinutes: a.repeatForMinutes ?? null,
      notifySupervisors: a.notifySupervisors, reason: null
    };
  }

  private loadGeofences(): void {
    if (this.geofences.length) return;
    this.gps.getGeofences({ isActive: true }).pipe(catchError(() => of([] as Geofence[]))).subscribe(list => { this.geofences = list ?? []; });
  }

  toggleAlertType(type: string): void {
    const e = this.autoEditor;
    if (!e) return;
    const list = e.alertTypes ?? [];
    e.alertTypes = list.includes(type) ? list.filter(t => t !== type) : [...list, type];
  }

  get autoIsCritical(): boolean { return !!this.autoEditor && CRITICAL_COMMANDS.has(this.autoEditor.commandType); }
  get autoSendCount(): number {
    const e = this.autoEditor;
    return e && !this.autoIsCritical ? plannedSendCount(e.repeatEveryMinutes, e.repeatForMinutes) : 1;
  }
  get autoPreview(): string {
    const e = this.autoEditor;
    if (!e) return '';
    const c = this.commands.find(x => x.type === e.commandType);
    return describeAction({
      commandLabel: c?.label ?? e.commandType, guard: this.autoIsCritical ? 'NeedsApproval' : 'Auto',
      repeatEveryMinutes: this.autoIsCritical ? null : e.repeatEveryMinutes,
      repeatForMinutes: this.autoIsCritical ? null : e.repeatForMinutes,
      notifySupervisors: e.notifySupervisors
    });
  }

  autoCanSave(): boolean {
    const e = this.autoEditor;
    if (!e || this.autoSaving || !e.name.trim()) return false;
    if (e.trigger === 'Alert' && !(e.alertTypes ?? []).length) return false;
    if (!!e.windowStart !== !!e.windowEnd) return false;
    return true;
  }

  saveAutomation(): void {
    const e = this.autoEditor;
    if (!e || !this.autoCanSave()) return;
    const critical = this.autoIsCritical;
    const repeat = !critical && !!e.repeatEveryMinutes && !!e.repeatForMinutes;
    this.autoSaving = true;
    this.gps.saveCommandAutomation(e.id, {
      name: e.name.trim(), trigger: e.trigger,
      alertTypes: e.trigger === 'Alert' ? e.alertTypes : null,
      geofenceId: e.trigger === 'Alert' ? e.geofenceId : null,
      windowStart: e.trigger === 'Alert' ? (e.windowStart || null) : null,
      windowEnd: e.trigger === 'Alert' ? (e.windowEnd || null) : null,
      offlineHours: e.trigger === 'Alert' && (e.alertTypes ?? []).includes('offline') ? (e.offlineHours || null) : null,
      rentalGraceHours: e.trigger === 'RentalOverdue' ? e.rentalGraceHours : null,
      branchId: e.branchId, commandType: e.commandType,
      repeatEveryMinutes: repeat ? Number(e.repeatEveryMinutes) : null,
      repeatForMinutes: repeat ? Number(e.repeatForMinutes) : null,
      notifySupervisors: e.notifySupervisors, reason: e.reason
    }).pipe(finalize(() => { this.autoSaving = false; })).subscribe({
      next: saved => {
        this.toast.success(`Automation "${saved.name}" saved.`);
        this.autoEditor = null;
        this.loadAutomations(true);
      },
      error: err => this.toast.error(this.errorText(err, 'The automation could not be saved'))
    });
  }

  toggleAutomation(a: CommandAutomation): void {
    this.autoBusy = a.id;
    this.gps.setCommandAutomationEnabled(a.id, !a.isEnabled).pipe(finalize(() => { this.autoBusy = null; })).subscribe({
      next: () => { this.toast.success(a.isEnabled ? 'Automation off' : 'Automation on'); this.loadAutomations(true); },
      error: err => this.toast.error(this.errorText(err, 'Could not change the automation'))
    });
  }

  deleteAutomation(a: CommandAutomation): void {
    if (!confirm(`Delete the automation "${a.name}"? Commands it already sent stay in Activity.`)) return;
    this.autoBusy = a.id;
    this.gps.deleteCommandAutomation(a.id).pipe(finalize(() => { this.autoBusy = null; })).subscribe({
      next: () => { this.toast.success('Automation deleted'); this.loadAutomations(true); },
      error: err => this.toast.error(this.errorText(err, 'Could not delete the automation'))
    });
  }

  openRuns(a: CommandAutomation): void {
    this.autoRunsFor = a;
    this.autoRuns = [];
    this.autoRunsLoading = true;
    this.gps.getCommandAutomationRuns(a.id, 100).pipe(finalize(() => { this.autoRunsLoading = false; })).subscribe({
      next: runs => { this.autoRuns = runs ?? []; },
      error: () => { this.autoRuns = []; }
    });
  }

  runClass(status: string): string {
    switch (status) {
      case 'Queued': return 'b-green';
      case 'Failed': return 'b-red';
      case 'Due': case 'Running': return 'b-blue';
      default: return 'b-gray';
    }
  }

  deviceName(id: number): string {
    const d = this.devices.find(x => x.id === id);
    return d ? this.vehicleTitle(d) : `Tracker #${id}`;
  }

  // ── Settings tab ────────────────────────────────────────────────────────
  private loadSettings(): void {
    this.gps.getCommandCenterSettings().pipe(catchError(() => of(null))).subscribe(s => {
      if (s) {
        this.settings = { ...DEFAULT_SETTINGS, ...s };
        this.settingsDraft = { ...this.settings };
      }
    });
  }

  get canEditSettings(): boolean { return this.can('Gps.CommandApprove'); }

  saveSettings(): void {
    if (!this.canEditSettings || this.settingsSaving) return;
    this.settingsSaving = true;
    const body: CommandCenterSettings = {
      engineCutoffMaxSpeedKmh: Number(this.settingsDraft.engineCutoffMaxSpeedKmh),
      maxPositionAgeMinutes: Math.round(Number(this.settingsDraft.maxPositionAgeMinutes)),
      requireApprovalForCritical: !!this.settingsDraft.requireApprovalForCritical,
      criticalExpiryMinutes: Math.round(Number(this.settingsDraft.criticalExpiryMinutes)),
      armedMaxMinutes: Math.round(Number(this.settingsDraft.armedMaxMinutes)),
      approvalTimeoutMinutes: Math.round(Number(this.settingsDraft.approvalTimeoutMinutes))
    };
    this.gps.updateCommandCenterSettings(body).pipe(finalize(() => { this.settingsSaving = false; })).subscribe({
      next: saved => {
        this.settings = { ...DEFAULT_SETTINGS, ...(saved || body) };
        this.settingsDraft = { ...this.settings };
        this.toast.success('Safety settings saved');
      },
      error: err => this.toast.error(this.errorText(err, 'Could not save settings'))
    });
  }

  resetSettingsDraft(): void { this.settingsDraft = { ...DEFAULT_SETTINGS }; }

  get settingsDirty(): boolean {
    return JSON.stringify(this.settings) !== JSON.stringify(this.settingsDraft);
  }

  // ── Helpers ─────────────────────────────────────────────────────────────
  trackById(_: number, x: { id: number }): number { return x.id; }

  private errorText(err: any, fallback: string): string {
    const msg: string = err?.error?.message || (err?.status ? err?.statusText : '') || '';
    return msg && msg !== 'OK' && msg !== 'Unknown Error' ? msg : fallback;
  }
}
