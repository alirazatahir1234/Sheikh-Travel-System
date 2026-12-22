import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from '../../../core/services/auth.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import {
  CustomerAlertContact,
  DeviceAlertCapability,
  DeviceSimStatusItem,
  GpsSimAlertsService,
  SimAlertDeliveryDashboard,
  SimNotificationLogItem,
  SimNotificationRule,
  SimNotificationTemplate,
  TestSimAlertResult,
  TrackerCommandReply,
  TrackerProvisionAllResult,
  TrackerProvisioningResult,
  UpsertCustomerAlertContactPayload
} from '../../../core/services/gps-sim-alerts.service';

/** Replies reach SheikhGo with the Traccar event sync (every ~10 s): poll this often, this many times. */
const REPLY_POLL_INTERVAL_MS = 5000;
const REPLY_POLL_ATTEMPTS = 12;
/** Allow for clock drift between the API server and Traccar when asking for "replies since this sync". */
const REPLY_CLOCK_SLACK_MS = 10000;

@Component({
  selector: 'app-gps-sim-alert-management',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  templateUrl: './gps-sim-alert-management.component.html',
  styleUrls: ['./gps-sim-alert-management.component.scss']
})
export class GpsSimAlertManagementComponent implements OnInit {
  private readonly api = inject(GpsSimAlertsService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(UiToastService);
  private readonly destroyRef = inject(DestroyRef);

  activeTab: 'dashboard' | 'rules' | 'contacts' | 'capabilities' | 'templates' = 'dashboard';
  loading = false;
  loadError: string | null = null;

  canManageDevices = false;
  canSendCommands = false;

  dashboard: SimAlertDeliveryDashboard | null = null;
  rules: SimNotificationRule[] = [];
  contacts: CustomerAlertContact[] = [];
  capabilities: DeviceAlertCapability[] = [];
  templates: SimNotificationTemplate[] = [];
  logs: SimNotificationLogItem[] = [];

  // Scope & Filters
  selectedRuleVehicleId: number | null = null;
  selectedContactVehicleId: number | null = null;
  logChannelFilter = '';
  logStatusFilter = '';

  savingRules = false;
  /** Set after rules are saved: the trackers keep their old alarm settings until they are synced. */
  rulesNeedTrackerSync = false;
  showSyncAllConfirm = false;
  syncingAll = false;
  syncAllResult: TrackerProvisionAllResult | null = null;
  savingContact = false;
  provisioningDeviceId: number | null = null;
  provisionResult: TrackerProvisioningResult | null = null;

  // Device replies: what the tracker answered ("OK!", "invalid command!").
  // 'sync' = replies since the last Sync via GPRS (paired with its commands); 'recent' = last 24 h.
  repliesDeviceId: number | null = null;
  repliesDeviceLabel = '';
  repliesMode: 'sync' | 'recent' = 'recent';
  commandReplies: TrackerCommandReply[] = [];
  loadingReplies = false;
  repliesError: string | null = null;
  private repliesSinceUtc: string | null = null;
  private repliesPollTimer: ReturnType<typeof setTimeout> | null = null;
  private repliesPollsLeft = 0;

  jimiEmailText = '';
  showJimiEmailModal = false;

  // Contact form
  showContactForm = false;
  useCustomContactEvents = false;
  contactSelectedEvents = new Set<string>();
  contactForm: UpsertCustomerAlertContactPayload = this.emptyContactForm();

  // Capability editor
  editingCap: DeviceAlertCapability | null = null;

  // Template editor & Test Console
  templateLanguageFilter: 'en' | 'ur' = 'en';
  editingTemplate: SimNotificationTemplate | null = null;
  savingTemplate = false;

  testForm = {
    vehicleId: null as number | null,
    gpsDeviceId: null as number | null,
    phoneNumber: '',
    eventType: 'collision',
    language: 'en' as 'en' | 'ur',
    smsMode: 'TrackerSim' as 'TrackerSim'
  };
  testingInFlight = false;
  lastTestResult: TestSimAlertResult | null = null;

  readonly allEventOptions = [
    { key: 'ignition_on', label: 'Ignition ON' },
    { key: 'ignition_off', label: 'Ignition OFF' },
    { key: 'geofence_enter', label: 'Geofence Enter' },
    { key: 'geofence_exit', label: 'Geofence Exit' },
    { key: 'collision', label: 'Collision' },
    { key: 'harsh_cornering', label: 'Harsh Cornering' },
    { key: 'harsh_braking', label: 'Harsh Braking' },
    { key: 'harsh_acceleration', label: 'Harsh Acceleration' },
    { key: 'speed_exceeded', label: 'Overspeed' },
    { key: 'power_cut', label: 'Power Disconnect' },
    { key: 'device_tamper', label: 'Device Tamper' },
    { key: 'low_battery', label: 'Low Battery' },
    { key: 'vehicle_movement', label: 'Vehicle Movement' },
    { key: 'sos', label: 'SOS Emergency' }
  ];

  get vehicleChoices(): { vehicleId: number; label: string; gpsDeviceId: number }[] {
    const seen = new Set<number>();
    const list: { vehicleId: number; label: string; gpsDeviceId: number }[] = [];
    for (const d of this.dashboard?.deviceSimStatuses ?? []) {
      if (d.vehicleId && !seen.has(d.vehicleId)) {
        seen.add(d.vehicleId);
        const label = [d.plateNumber, d.vehicleName].filter(Boolean).join(' · ') || `Vehicle #${d.vehicleId}`;
        list.push({ vehicleId: d.vehicleId, label, gpsDeviceId: d.gpsDeviceId });
      }
    }
    return list;
  }

  /** Count of active contacts in the selected vehicle scope whose number has not reached every tracker yet. */
  get selectedVehicleUnsyncedCount(): number {
    const vid = this.selectedContactVehicleId;
    return this.contacts
      .filter(c => c.isActive)
      .filter(c => vid == null || c.vehicleId == null || c.vehicleId === vid)
      .filter(c => c.syncedTrackerCount < c.targetTrackerCount)
      .length;
  }

  /** The DeviceSimStatus row for the vehicle filter — the "Push to tracker" button's target. */
  get selectedVehicleDevice(): DeviceSimStatusItem | null {
    const vid = this.selectedContactVehicleId;
    if (vid == null) return null;
    return this.dashboard?.deviceSimStatuses?.find(d => d.vehicleId === vid) ?? null;
  }

  /** "Push to tracker" on the Contacts tab: send SOS,D + SOS,A + CENTER,A for this vehicle's tracker. */
  pushSelectedVehicleToTracker(): void {
    const device = this.selectedVehicleDevice;
    if (!device) {
      this.toast.warning('Select a vehicle first, or no tracker is linked to it.');
      return;
    }
    const unsynced = this.selectedVehicleUnsyncedCount;
    const msg = unsynced > 0
      ? `Push ${unsynced} unsaved change${unsynced === 1 ? '' : 's'} to ${device.plateNumber || device.vehicleName || 'the tracker'} via GPRS? The tracker SIM may be billed for an alarm SMS.`
      : `Re-push all contacts to ${device.plateNumber || device.vehicleName || 'the tracker'} via GPRS? The tracker SIM may be billed for an alarm SMS.`;
    if (!confirm(msg)) return;
    this.provisionDevice(device, true);
  }

  ngOnInit(): void {
    this.canManageDevices = this.auth.hasPermission('Gps.DeviceManage');
    this.canSendCommands = this.auth.hasPermission('Gps.CommandSend');
    this.destroyRef.onDestroy(() => this.stopRepliesPolling());
    this.refreshAll();
  }

  refreshAll(): void {
    this.loading = true;
    this.loadError = null;
    this.api.getDashboard().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: dash => {
        this.dashboard = dash ?? null;
        this.loading = false;
        const statuses = dash?.deviceSimStatuses ?? [];
        if (!this.testForm.gpsDeviceId && statuses.length > 0) {
          this.testForm.gpsDeviceId = statuses[0].gpsDeviceId;
          this.testForm.vehicleId = statuses[0].vehicleId ?? null;
        }
      },
      error: err => {
        this.loading = false;
        this.loadError = this.describeApiError(err, 'Unable to load Alert & Notification Management dashboard.');
      }
    });

    this.loadRules();
    this.loadContacts();
    this.loadCapabilities();
    this.loadTemplates();
    this.loadLogs();
  }

  loadRules(): void {
    this.api.getRules(this.selectedRuleVehicleId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: list => (this.rules = list ?? []),
      error: () => { /* surfaced via dashboard loadError */ }
    });
  }

  /** Turns Tracker SIM SMS on for every active rule and saves at once. */
  toggleAllTrackerSms(enabled: boolean): void {
    // A server-side geofence crossing never reaches the tracker, so its SMS box stays as it is.
    this.rules = this.rules.map(r =>
      this.isServerSideGeofence(r) ? r : { ...r, trackerSimSmsEnabled: enabled });
    const count = this.rules.filter(r => r.isEnabled).length;
    this.saveRules(`Tracker SIM SMS ${enabled ? 'on' : 'off'} for ${count} active event(s).`);
  }

  /**
   * Auto-Call on for the Critical events whose tracker command can place a call, and saves at once.
   * Nothing is changed when no tracker in this scope can call from its SIM.
   */
  toggleAllAutoCalls(enabled: boolean): void {
    if (enabled && !this.ruleScopeCanCall) {
      this.toast.warning('No tracker in this scope can place calls from its SIM (see Tracker Firmware Capabilities). Nothing changed.');
      return;
    }
    let changed = 0;
    this.rules = this.rules.map(r => {
      if (!r.supportsAutoCall || r.priority !== 'Critical') return r;
      changed++;
      return { ...r, autoCallMode: enabled ? 'TrackerSim' : 'Off' };
    });
    this.saveRules(`Auto-Call ${enabled ? 'on' : 'off'} for ${changed} Critical event(s).`);
  }

  private isServerSideGeofence(r: SimNotificationRule): boolean {
    return (r.eventType === 'geofence_enter' || r.eventType === 'geofence_exit') && r.geofenceEvaluationMode === 'ServerSide';
  }

  /** Trackers the Rules tab's policy applies to: the selected vehicle's, or every tracker for the company default. */
  get ruleScopeDevices(): DeviceSimStatusItem[] {
    const all = this.dashboard?.deviceSimStatuses ?? [];
    return this.selectedRuleVehicleId == null ? all : all.filter(d => d.vehicleId === this.selectedRuleVehicleId);
  }

  get ruleScopeCanCall(): boolean {
    return this.ruleScopeDevices.some(d => d.supportsDirectTrackerVoiceCall);
  }

  /** Trackers in the Rules scope that cannot call: their Auto-Call rows become SMS only. */
  get ruleScopeNoCallDevices(): DeviceSimStatusItem[] {
    return this.ruleScopeDevices.filter(d => !d.supportsDirectTrackerVoiceCall);
  }

  get ruleScopeNoCallLabel(): string {
    return this.ruleScopeNoCallDevices.map(d => `${d.plateNumber || d.deviceName} (${d.modelName})`).join(', ');
  }

  saveRules(successMessage = 'Notification & Tracker SIM alert rules saved.'): void {
    this.savingRules = true;
    this.api.saveRules(this.selectedRuleVehicleId, this.rules).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.savingRules = false;
        this.rulesNeedTrackerSync = true;
        this.toast.success(`${successMessage} Sync the trackers so they use the new settings.`);
        this.loadRules();
      },
      error: err => {
        this.savingRules = false;
        this.toast.error(this.describeApiError(err, 'Failed to save alert rules.'));
        this.loadRules();
      }
    });
  }

  get syncableDeviceCount(): number {
    return (this.dashboard?.deviceSimStatuses ?? []).filter(d => d.isTraccarLinked).length;
  }

  syncAllTrackers(): void {
    this.showSyncAllConfirm = false;
    this.syncingAll = true;
    this.api.provisionAllDevices().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.syncingAll = false;
        this.syncAllResult = res;
        this.rulesNeedTrackerSync = false;
        this.toast.success(
          `Sent ${res.commandsSentViaGprs} command(s) to ${res.devicesSynced} of ${res.devicesAttempted} tracker(s).`);
        this.loadContacts();
        this.refreshDashboardOnly();
      },
      error: err => {
        this.syncingAll = false;
        this.toast.error(this.describeApiError(err, 'Sync all trackers failed.'));
      }
    });
  }

  loadContacts(): void {
    this.api.getContacts(this.selectedContactVehicleId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: list => {
        this.contacts = list ?? [];
        if (!this.testForm.phoneNumber && this.contacts.length > 0) {
          this.testForm.phoneNumber = this.contacts.find(c => c.isActive)?.phoneNumber ?? '';
        }
      },
      error: () => { /* surfaced via dashboard loadError */ }
    });
  }

  /**
   * First SOS slot no active contact on the same tracker uses. A tracker holds the fleet-wide
   * contacts plus its own vehicle's; a fleet-wide contact shares slots with every vehicle's.
   */
  nextFreeSlot(vehicleId: number | null, exceptContactId: number | null = null): number {
    const used = new Set(
      this.contacts
        .filter(c => c.isActive && c.id !== exceptContactId)
        .filter(c => vehicleId == null || c.vehicleId == null || c.vehicleId === vehicleId)
        .map(c => c.slotIndex)
    );
    return [1, 2, 3].find(n => !used.has(n)) ?? 1;
  }

  onContactScopeChange(): void {
    if (!this.contactForm.id) {
      this.contactForm.slotIndex = this.nextFreeSlot(this.contactForm.vehicleId ?? null);
    }
  }

  /** True when the form asks for Auto-Call but no tracker the contact would sit on can place calls. */
  get contactAutoCallUnsupported(): boolean {
    if (!this.contactForm.receiveAutoVoiceCall) return false;
    const all = this.dashboard?.deviceSimStatuses ?? [];
    const scope = this.contactForm.vehicleId == null ? all : all.filter(d => d.vehicleId === this.contactForm.vehicleId);
    return scope.length > 0 && !scope.some(d => d.supportsDirectTrackerVoiceCall);
  }

  openNewContact(): void {
    this.contactForm = this.emptyContactForm();
    this.contactForm.vehicleId = this.selectedContactVehicleId;
    this.contactForm.slotIndex = this.nextFreeSlot(this.selectedContactVehicleId);
    this.useCustomContactEvents = false;
    this.contactSelectedEvents.clear();
    this.showContactForm = true;
  }

  editContact(c: CustomerAlertContact): void {
    this.contactForm = {
      id: c.id,
      vehicleId: c.vehicleId ?? null,
      gpsDeviceId: c.gpsDeviceId ?? null,
      contactName: c.contactName,
      phoneNumber: c.phoneNumber,
      mobileOperator: c.mobileOperator,
      slotIndex: c.slotIndex,
      preferredLanguage: c.preferredLanguage,
      receiveDirectTrackerSms: c.receiveDirectTrackerSms,
      receiveServerSmsFallback: c.receiveServerSmsFallback,
      receiveAutoVoiceCall: c.receiveAutoVoiceCall,
      receivePush: c.receivePush,
      subscribedEvents: c.subscribedEvents ?? null,
      isActive: c.isActive
    };
    this.useCustomContactEvents = Boolean(c.subscribedEvents && c.subscribedEvents.length > 0);
    this.contactSelectedEvents = new Set(c.subscribedEvents ?? []);
    this.showContactForm = true;
  }

  toggleContactEvent(eventKey: string): void {
    if (this.contactSelectedEvents.has(eventKey)) {
      this.contactSelectedEvents.delete(eventKey);
    } else {
      this.contactSelectedEvents.add(eventKey);
    }
  }

  saveContact(): void {
    if (!this.contactForm.contactName.trim() || !this.contactForm.phoneNumber.trim()) {
      this.toast.warning('Contact name and mobile number are required.');
      return;
    }
    this.savingContact = true;
    const payload: UpsertCustomerAlertContactPayload = {
      ...this.contactForm,
      subscribedEvents: this.useCustomContactEvents ? Array.from(this.contactSelectedEvents) : null
    };
    this.api.upsertContact(payload).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.savingContact = false;
        this.showContactForm = false;
        this.toast.success('Customer SIM alert contact saved.');
        this.loadContacts();
        this.refreshDashboardOnly();
      },
      error: err => {
        this.savingContact = false;
        this.toast.error(this.describeApiError(err, 'Unable to save contact.'));
      }
    });
  }

  removeContact(c: CustomerAlertContact): void {
    if (!confirm(`Remove ${c.contactName} (${c.phoneNumber}) from alert contacts?`)) return;
    this.api.deleteContact(c.id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.toast.success('Contact removed.');
        this.loadContacts();
        this.refreshDashboardOnly();
      },
      error: err => this.toast.error(this.describeApiError(err, 'Unable to remove contact.'))
    });
  }

  provisionDevice(device: DeviceSimStatusItem, sendViaGprs: boolean): void {
    this.provisioningDeviceId = device.gpsDeviceId;
    this.api.provisionDeviceSim(device.gpsDeviceId, sendViaGprs).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.provisioningDeviceId = null;
        this.provisionResult = res;
        if (this.repliesMode === 'sync') this.closeReplies();
        if (sendViaGprs) {
          this.toast.success(`Dispatched ${res.commandsSentViaGprs}/${res.commandsCompiled} command(s) to ${res.deviceName}.`);
          this.loadContacts();
          this.refreshDashboardOnly();
          if (res.commandsSentViaGprs > 0) {
            const since = new Date(new Date(res.dispatchedAtUtc).getTime() - REPLY_CLOCK_SLACK_MS).toISOString();
            this.startReplies(res.gpsDeviceId, device.plateNumber || res.deviceName, since, 'sync', REPLY_POLL_ATTEMPTS);
          }
        }
      },
      error: err => {
        this.provisioningDeviceId = null;
        this.toast.error(err?.error?.message || 'Tracker SIM provisioning failed.');
      }
    });
  }

  closeProvisionResult(): void {
    if (this.repliesMode === 'sync') this.closeReplies();
    this.provisionResult = null;
  }

  /** Last 24 h of the tracker's replies, e.g. to read the answer to a Test command. */
  showRecentReplies(device: DeviceSimStatusItem): void {
    const since = new Date(Date.now() - 24 * 60 * 60 * 1000).toISOString();
    this.startReplies(device.gpsDeviceId, device.plateNumber || device.deviceName, since, 'recent', 0);
  }

  loadReplies(): void {
    const deviceId = this.repliesDeviceId;
    if (!deviceId) return;
    this.loadingReplies = true;
    this.api.getCommandReplies(deviceId, this.repliesSinceUtc).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: list => {
        if (this.repliesDeviceId !== deviceId) return;
        this.loadingReplies = false;
        this.repliesError = null;
        this.commandReplies = list ?? [];
        this.scheduleRepliesPoll();
      },
      error: err => {
        if (this.repliesDeviceId !== deviceId) return;
        this.loadingReplies = false;
        this.repliesError = this.describeApiError(err, 'Could not load the tracker replies.');
        this.scheduleRepliesPoll();
      }
    });
  }

  closeReplies(): void {
    this.stopRepliesPolling();
    this.repliesDeviceId = null;
    this.repliesMode = 'recent';
    this.commandReplies = [];
    this.repliesError = null;
    this.loadingReplies = false;
  }

  get repliesStillComing(): boolean {
    return this.loadingReplies || this.repliesPollTimer !== null;
  }

  /** True when the reply column below pairs replies with this sync's commands. */
  get showSyncReplies(): boolean {
    return !!this.provisionResult
      && this.provisionResult.commandsSentViaGprs > 0
      && this.repliesMode === 'sync'
      && this.repliesDeviceId === this.provisionResult.gpsDeviceId;
  }

  /**
   * The tracker answers commands in the order it gets them, so the n-th command sent in this
   * sync is paired with the n-th reply received after it. A lost or extra reply shifts the pairing,
   * which is why the raw list is shown too.
   */
  replyForCommand(index: number): TrackerCommandReply | null {
    const commands = this.provisionResult?.commands ?? [];
    if (!this.showSyncReplies || !commands[index]?.sentViaGprs) return null;
    let sentBefore = 0;
    for (let i = 0; i < index; i++) {
      if (commands[i].sentViaGprs) sentBefore++;
    }
    return this.commandReplies[sentBefore] ?? null;
  }

  private startReplies(gpsDeviceId: number, label: string, sinceUtc: string, mode: 'sync' | 'recent', polls: number): void {
    this.stopRepliesPolling();
    this.repliesDeviceId = gpsDeviceId;
    this.repliesDeviceLabel = label;
    this.repliesMode = mode;
    this.repliesSinceUtc = sinceUtc;
    this.commandReplies = [];
    this.repliesError = null;
    this.repliesPollsLeft = polls;
    this.loadReplies();
  }

  private scheduleRepliesPoll(): void {
    if (this.repliesPollTimer) {
      clearTimeout(this.repliesPollTimer);
      this.repliesPollTimer = null;
    }
    const expected = this.repliesMode === 'sync' ? (this.provisionResult?.commandsSentViaGprs ?? 0) : 0;
    if (this.repliesPollsLeft <= 0 || (expected > 0 && this.commandReplies.length >= expected)) return;
    this.repliesPollsLeft--;
    this.repliesPollTimer = setTimeout(() => {
      this.repliesPollTimer = null;
      this.loadReplies();
    }, REPLY_POLL_INTERVAL_MS);
  }

  private stopRepliesPolling(): void {
    if (this.repliesPollTimer) clearTimeout(this.repliesPollTimer);
    this.repliesPollTimer = null;
    this.repliesPollsLeft = 0;
  }

  loadCapabilities(): void {
    this.api.getCapabilities().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: list => (this.capabilities = list ?? []),
      error: () => { /* surfaced via dashboard loadError */ }
    });
  }

  startEditCapability(cap: DeviceAlertCapability): void {
    this.editingCap = { ...cap };
  }

  saveCapability(): void {
    if (!this.editingCap) return;
    this.api.upsertCapability({
      catalogKey: this.editingCap.catalogKey,
      gpsDeviceId: this.editingCap.gpsDeviceId,
      supportsDirectTrackerSms: this.editingCap.supportsDirectTrackerSms,
      supportsDirectTrackerVoiceCall: this.editingCap.supportsDirectTrackerVoiceCall,
      supportsPerEventSmsToggle: this.editingCap.supportsPerEventSmsToggle,
      supportsDeviceSideGeofence: this.editingCap.supportsDeviceSideGeofence,
      maxAuthorizedNumbers: this.editingCap.maxAuthorizedNumbers,
      firmwareVerificationStatus: this.editingCap.firmwareVerificationStatus,
      notes: this.editingCap.notes
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.toast.success(`Updated capability profile for ${this.editingCap?.modelName}.`);
        this.editingCap = null;
        this.loadCapabilities();
        this.refreshDashboardOnly();
      },
      error: () => this.toast.error('Failed to update tracker capability.')
    });
  }

  openJimiInquiryModal(): void {
    const vg03Count = (this.dashboard?.deviceSimStatuses ?? []).filter(
      d => (d.catalogKey ?? '').toLowerCase() === 'jimi_vg03' || d.modelName.toUpperCase().includes('VG03')
    ).length;
    this.api.getJimiInquiryEmail(Math.max(vg03Count, 1)).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.jimiEmailText = res.emailBody;
        this.showJimiEmailModal = true;
      },
      error: err => this.toast.error(this.describeApiError(err, 'Unable to load Jimi inquiry email.'))
    });
  }

  copyText(text: string, label: string): void {
    void navigator.clipboard?.writeText(text);
    this.toast.success(`${label} copied to clipboard.`);
  }

  loadTemplates(): void {
    this.api.getTemplates(this.templateLanguageFilter).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: list => (this.templates = list ?? []),
      error: () => { /* surfaced via dashboard loadError */ }
    });
  }

  startEditTemplate(tpl: SimNotificationTemplate): void {
    this.editingTemplate = { ...tpl };
  }

  saveTemplate(): void {
    if (!this.editingTemplate) return;
    this.savingTemplate = true;
    this.api.upsertTemplate({
      eventType: this.editingTemplate.eventType,
      language: this.editingTemplate.language,
      channel: this.editingTemplate.channel,
      titleTemplate: this.editingTemplate.titleTemplate,
      bodyTemplate: this.editingTemplate.bodyTemplate
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.savingTemplate = false;
        this.editingTemplate = null;
        this.toast.success('Template updated.');
        this.loadTemplates();
      },
      error: () => {
        this.savingTemplate = false;
        this.toast.error('Failed to update template.');
      }
    });
  }

  runTestSms(): void {
    if (!this.testForm.phoneNumber.trim()) {
      this.toast.warning('Enter a mobile number for Test SMS.');
      return;
    }
    this.testingInFlight = true;
    this.api.testSms({
      vehicleId: this.testForm.vehicleId,
      gpsDeviceId: this.testForm.gpsDeviceId,
      phoneNumber: this.testForm.phoneNumber,
      eventType: this.testForm.eventType,
      language: this.testForm.language,
      mode: this.testForm.smsMode
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.testingInFlight = false;
        this.lastTestResult = res;
        this.loadLogs();
        this.refreshDashboardOnly();
      },
      error: err => {
        this.testingInFlight = false;
        this.toast.error(err?.error?.message || 'Test SMS failed.');
      }
    });
  }

  runTestCall(): void {
    if (!this.testForm.phoneNumber.trim()) {
      this.toast.warning('Enter a mobile number for Test Call.');
      return;
    }
    this.testingInFlight = true;
    this.api.testCall({
      vehicleId: this.testForm.vehicleId,
      gpsDeviceId: this.testForm.gpsDeviceId,
      phoneNumber: this.testForm.phoneNumber,
      eventType: this.testForm.eventType,
      language: this.testForm.language,
      mode: 'ServerVoiceCall'
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.testingInFlight = false;
        this.lastTestResult = res;
        this.loadLogs();
        this.refreshDashboardOnly();
      },
      error: err => {
        this.testingInFlight = false;
        this.toast.error(err?.error?.message || 'Test Call failed.');
      }
    });
  }

  loadLogs(): void {
    this.api.getLogs({
      channel: this.logChannelFilter || undefined,
      status: this.logStatusFilter || undefined,
      limit: 80
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: list => (this.logs = list ?? []),
      error: () => { /* surfaced via dashboard loadError */ }
    });
  }

  retryQueue(): void {
    this.api.retryQueue().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.toast.success(`Re-queued ${res.retried} failed/unconfigured alert(s) for retry.`);
        this.refreshDashboardOnly();
        this.loadLogs();
      },
      error: err => this.toast.error(this.describeApiError(err, 'Failed to retry alert queue.'))
    });
  }

  private refreshDashboardOnly(): void {
    this.api.getDashboard().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: dash => (this.dashboard = dash ?? null),
      error: () => { /* non-blocking background refresh */ }
    });
  }

  private describeApiError(err: unknown, fallback: string): string {
    const httpErr = err as { status?: number; error?: { message?: string; detail?: string } };
    const serverMsg = httpErr?.error?.message || httpErr?.error?.detail;
    if (serverMsg) return serverMsg;
    if (httpErr?.status === 403) {
      return 'Access denied. Select a specific company in the top bar and confirm your role has GPS Alert View permission.';
    }
    if (httpErr?.status === 402) {
      return 'GPS Tracking is not enabled for this company plan.';
    }
    return fallback;
  }

  private emptyContactForm(): UpsertCustomerAlertContactPayload {
    return {
      id: null,
      vehicleId: null,
      gpsDeviceId: null,
      contactName: '',
      phoneNumber: '+92300',
      mobileOperator: 'Auto',
      slotIndex: 1,
      preferredLanguage: 'en',
      receiveDirectTrackerSms: true,
      receiveServerSmsFallback: false,
      receiveAutoVoiceCall: true,
      receivePush: true,
      subscribedEvents: null,
      isActive: true
    };
  }
}
