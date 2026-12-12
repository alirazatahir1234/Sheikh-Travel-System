import { CommonModule } from '@angular/common';
import { Component, EventEmitter, Input, OnChanges, Output, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  EmergencyContact,
  GuardianAiService,
  GuardianVehicleSummary,
  VehicleSecurityOwner,
  VehicleSecurityProfile,
} from './guardian-ai.service';

@Component({
  selector: 'app-guardian-vehicle-profile-drawer',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    @if (vehicle) {
      <div class="drawer-card">
        <div class="panel-header">
          <div>
            <h3>Security Profile &amp; Contacts · {{ vehicle.vehicleName }} ({{ vehicle.plateNumber }})</h3>
            <p class="muted">Configure authorized hours, per-event switches, parking geofence radius, vehicle owner, and emergency contacts.</p>
          </div>
          <button class="btn-sm" (click)="closed.emit()">Close</button>
        </div>

        @if (statusMsg()) {
          <div class="notice">{{ statusMsg() }}</div>
        }

        @if (profile(); as p) {
          <div class="grid-2">
            <section class="sub-box">
              <h4>Protection &amp; Parking Geofence</h4>
              <div class="field-row">
                <label>Arm Mode</label>
                <select [(ngModel)]="armMode">
                  <option value="Manual">Manual</option>
                  <option value="Scheduled">Scheduled (Outside Authorized Hours)</option>
                  <option value="IgnitionOff">IgnitionOff (Auto-arm after 5m parked)</option>
                  <option value="Geofence">Geofence (Auto-arm inside zone)</option>
                </select>
              </div>
              <div class="field-row">
                <label>Authorized Hours (0–23)</label>
                <div class="inline-pair">
                  <input type="number" min="0" max="23" placeholder="Start" [(ngModel)]="authorizedStartHour" />
                  <span>to</span>
                  <input type="number" min="0" max="23" placeholder="End" [(ngModel)]="authorizedEndHour" />
                </div>
              </div>
              <div class="field-row">
                <label class="chk">
                  <input type="checkbox" [(ngModel)]="parkingGeofenceEnabled" />
                  <span>Auto parking geofence on arm</span>
                </label>
                <input type="number" min="25" max="5000" [(ngModel)]="parkingRadiusMeters" style="width:90px" /> m
              </div>
              <div class="switches-grid">
                <label class="chk"><input type="checkbox" [(ngModel)]="alertIgnition" /> Unauthorized Ignition</label>
                <label class="chk"><input type="checkbox" [(ngModel)]="alertMovement" /> Unauthorized Movement</label>
                <label class="chk"><input type="checkbox" [(ngModel)]="alertPowerCut" /> Power Cut</label>
                <label class="chk"><input type="checkbox" [(ngModel)]="alertGeofence" /> Geofence / Parking Exit</label>
                <label class="chk"><input type="checkbox" [(ngModel)]="alertOffline" /> Offline / Signal Loss</label>
                <label class="chk"><input type="checkbox" [(ngModel)]="alertTamper" /> Device Tamper</label>
              </div>
              <button class="btn-sm primary" (click)="saveProfile()" [disabled]="saving()">
                {{ saving() ? 'Saving...' : 'Save Security Profile' }}
              </button>
            </section>

            <section class="sub-box">
              <h4>Primary Vehicle Security Owner</h4>
              <p class="muted">Alerted first on Levels 1–3. Leave blank to fall back to active rental customer / assigned driver / tenant OWNER.</p>
              <div class="field-row">
                <label>Owner Phone</label>
                <input type="text" placeholder="+92300..." [(ngModel)]="ownerPhone" />
              </div>
              <p class="muted">This number also gets this vehicle's alert SMS (ignition, geofence, overspeed), when SMS is on for the company.</p>
              <div class="field-row">
                <label>Owner User ID (optional)</label>
                <input type="number" placeholder="User ID" [(ngModel)]="ownerUserId" />
              </div>
              <button class="btn-sm primary" (click)="saveOwner()">Save Vehicle Owner</button>

              <h4 style="margin-top: 16px;">Emergency Contacts (Level 4)</h4>
              <div class="contact-form">
                <input type="text" placeholder="Name" [(ngModel)]="newContactName" />
                <input type="text" placeholder="Relation" [(ngModel)]="newContactRelation" />
                <input type="text" placeholder="Phone (+92...)" [(ngModel)]="newContactPhone" />
                <label class="chk"><input type="checkbox" [(ngModel)]="newContactVoice" /> Voice Call</label>
                <button class="btn-sm primary" (click)="addContact()">Add</button>
              </div>
              <table class="mini-table">
                <tbody>
                  @for (c of contacts(); track c.id) {
                    <tr>
                      <td><strong>{{ c.name }}</strong> <span class="muted">{{ c.relationship || '' }}</span></td>
                      <td>{{ c.phoneNumber }}</td>
                      <td class="muted">
                        {{ c.receiveSms ? 'SMS ' : '' }}{{ c.receiveWhatsApp ? 'WA ' : '' }}{{ c.receiveVoiceCall ? 'Voice' : '' }}
                      </td>
                      <td><button class="btn-sm" (click)="removeContact(c.id)">Remove</button></td>
                    </tr>
                  } @empty {
                    <tr><td colspan="4" class="muted">No emergency contacts yet.</td></tr>
                  }
                </tbody>
              </table>
            </section>
          </div>
        }
      </div>
    }
  `,
  styles: [`
    .drawer-card { background: #fff; border: 1px solid #cbd5e1; border-radius: 12px; padding: 16px; margin-top: 16px; }
    .panel-header { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; margin-bottom: 12px; }
    .panel-header h3 { margin: 0; font-size: 16px; color: #0f172a; }
    .muted { color: #64748b; font-size: 12px; margin: 2px 0 0; }
    .notice { background: #ecfdf5; color: #065f46; border: 1px solid #a7f3d0; padding: 8px 12px; border-radius: 8px; margin-bottom: 12px; font-size: 13px; }
    .grid-2 { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; }
    @media (max-width: 900px) { .grid-2 { grid-template-columns: 1fr; } }
    .sub-box { border: 1px solid #e2e8f0; border-radius: 10px; padding: 14px; }
    .sub-box h4 { margin: 0 0 10px; font-size: 14px; color: #0f172a; }
    .field-row { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 10px; font-size: 13px; }
    .field-row input, .field-row select { border: 1px solid #cbd5e1; border-radius: 6px; padding: 5px 8px; font-size: 13px; }
    .inline-pair { display: flex; align-items: center; gap: 6px; }
    .inline-pair input { width: 64px; }
    .switches-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; margin: 10px 0 12px; font-size: 12px; }
    .chk { display: inline-flex; align-items: center; gap: 6px; }
    .contact-form { display: flex; gap: 6px; flex-wrap: wrap; margin-bottom: 10px; }
    .contact-form input { border: 1px solid #cbd5e1; border-radius: 6px; padding: 5px 8px; font-size: 12px; width: 120px; }
    .mini-table { width: 100%; border-collapse: collapse; font-size: 12px; }
    .mini-table td { padding: 6px 4px; border-top: 1px solid #f1f5f9; }
    .btn-sm { border: 1px solid #cbd5e1; background: #fff; border-radius: 6px; padding: 5px 10px; font-size: 12px; font-weight: 600; cursor: pointer; }
    .btn-sm.primary { background: #0f766e; border-color: #0f766e; color: #fff; }
  `]
})
export class GuardianVehicleProfileDrawerComponent implements OnChanges {
  private readonly guardian = inject(GuardianAiService);

  @Input() vehicle: GuardianVehicleSummary | null = null;
  @Output() closed = new EventEmitter<void>();
  @Output() saved = new EventEmitter<void>();

  readonly profile = signal<VehicleSecurityProfile | null>(null);
  readonly contacts = signal<EmergencyContact[]>([]);
  readonly saving = signal(false);
  readonly statusMsg = signal<string | null>(null);

  armMode = 'Manual';
  authorizedStartHour: number | null = null;
  authorizedEndHour: number | null = null;
  parkingGeofenceEnabled = true;
  parkingRadiusMeters = 100;
  alertIgnition = true;
  alertMovement = true;
  alertPowerCut = true;
  alertGeofence = true;
  alertOffline = true;
  alertTamper = true;

  ownerUserId: number | null = null;
  ownerPhone = '';

  newContactName = '';
  newContactRelation = '';
  newContactPhone = '';
  newContactVoice = true;

  ngOnChanges(): void {
    if (!this.vehicle) return;
    this.statusMsg.set(null);
    const vid = this.vehicle.vehicleId;

    this.guardian.getVehicleProfile(vid).subscribe((p) => {
      this.profile.set(p);
      this.armMode = p.armMode || 'Manual';
      this.authorizedStartHour = p.authorizedStartHour ?? null;
      this.authorizedEndHour = p.authorizedEndHour ?? null;
      this.parkingGeofenceEnabled = p.parkingGeofenceEnabled ?? true;
      this.parkingRadiusMeters = p.parkingRadiusMeters ?? 100;
      this.alertIgnition = p.alertOnUnauthorizedIgnition;
      this.alertMovement = p.alertOnUnauthorizedMovement;
      this.alertPowerCut = p.alertOnPowerCut;
      this.alertGeofence = p.alertOnGeofenceExit;
      this.alertOffline = p.alertOnOffline;
      this.alertTamper = p.alertOnTamper;
    });

    this.guardian.getVehicleOwner(vid).subscribe((o: VehicleSecurityOwner) => {
      this.ownerUserId = o.ownerUserId ?? null;
      this.ownerPhone = o.ownerPhone ?? '';
    });

    this.loadContacts(vid);
  }

  saveProfile(): void {
    const p = this.profile();
    if (!this.vehicle || !p) return;
    this.saving.set(true);
    this.guardian.updateVehicleProfile(this.vehicle.vehicleId, {
      isArmed: p.isArmed,
      armMode: this.armMode,
      authorizedStartHour: this.authorizedStartHour,
      authorizedEndHour: this.authorizedEndHour,
      alertOnUnauthorizedIgnition: this.alertIgnition,
      alertOnUnauthorizedMovement: this.alertMovement,
      alertOnPowerCut: this.alertPowerCut,
      alertOnGeofenceExit: this.alertGeofence,
      alertOnOffline: this.alertOffline,
      alertOnTamper: this.alertTamper,
      parkingGeofenceEnabled: this.parkingGeofenceEnabled,
      parkingRadiusMeters: this.parkingRadiusMeters,
      armingMode: p.armingMode,
      autoArmDelayMinutes: p.autoArmDelayMinutes
    }).subscribe({
      next: (updated) => {
        this.profile.set(updated);
        this.saving.set(false);
        this.statusMsg.set('Vehicle security profile saved.');
        this.saved.emit();
      },
      error: () => {
        this.saving.set(false);
        this.statusMsg.set('Could not save profile.');
      }
    });
  }

  saveOwner(): void {
    if (!this.vehicle) return;
    this.guardian.setVehicleOwner(this.vehicle.vehicleId, {
      ownerUserId: this.ownerUserId || null,
      ownerPhone: this.ownerPhone.trim() || null
    }).subscribe({
      next: () => {
        this.statusMsg.set('Primary security owner updated.');
        this.saved.emit();
      },
      error: () => this.statusMsg.set('Could not update vehicle owner.')
    });
  }

  addContact(): void {
    if (!this.vehicle || !this.newContactName.trim() || !this.newContactPhone.trim()) return;
    this.guardian.addEmergencyContact(this.vehicle.vehicleId, {
      name: this.newContactName.trim(),
      relationship: this.newContactRelation.trim() || undefined,
      phoneNumber: this.newContactPhone.trim(),
      priorityOrder: this.contacts().length + 1,
      receiveSms: true,
      receiveWhatsApp: true,
      receiveVoiceCall: this.newContactVoice
    }).subscribe(() => {
      this.newContactName = '';
      this.newContactRelation = '';
      this.newContactPhone = '';
      this.loadContacts(this.vehicle!.vehicleId);
    });
  }

  removeContact(contactId: number): void {
    if (!this.vehicle) return;
    this.guardian.deleteEmergencyContact(contactId).subscribe(() => this.loadContacts(this.vehicle!.vehicleId));
  }

  private loadContacts(vehicleId: number): void {
    this.guardian.getEmergencyContacts(vehicleId).subscribe((rows) => this.contacts.set(rows));
  }
}
