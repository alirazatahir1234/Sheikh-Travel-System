import { ChangeDetectionStrategy, Component, HostListener, OnInit, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { CreateVehicleData, VehicleDetail } from '../core/models';
import { ToastService } from '../core/toast.service';

/** "+ Add vehicle" and profile "Edit" share this drawer. */
@Component({
  selector: 'sg-vehicle-form-drawer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule],
  template: `
    <div class="scrim" (click)="closed.emit()"></div>
    <section class="drawer narrow" role="dialog" aria-modal="true" [attr.aria-label]="edit() ? 'Edit vehicle' : 'Add vehicle'">
      <div class="d-head">
        <div class="spacer"><div class="muted" style="font-size:12px">Vehicles</div><h2 style="margin:2px 0 0;font-size:20px">{{ edit() ? 'Edit ' + edit()!.live.plate : 'Add vehicle' }}</h2></div>
        <button type="button" class="close-x" aria-label="Close" (click)="closed.emit()">×</button>
      </div>
      <form class="d-body form" (ngSubmit)="save()" id="vehicleForm">
        <div class="eyebrow">Vehicle</div>
        <div class="grid">
          <label class="field">Registration / plate *<input name="plate" required maxlength="30" [(ngModel)]="m.registrationNo" placeholder="e.g. LEB-8825" /></label>
          <label class="field">Vehicle code<input name="code" [(ngModel)]="m.vehicleCode" placeholder="Auto if empty" /></label>
          <label class="field">Make<input name="make" [(ngModel)]="m.make" placeholder="Toyota" /></label>
          <label class="field">Model<input name="model" [(ngModel)]="m.model" placeholder="Corolla" /></label>
          <label class="field">Year<input name="year" type="number" min="1980" [max]="maxYear" [(ngModel)]="m.year" /></label>
          <label class="field">Color<input name="color" [(ngModel)]="m.color" /></label>
          <label class="field">Type<select name="type" [(ngModel)]="m.vehicleType"><option [ngValue]="null">Not set</option>@for (t of types; track t) { <option [ngValue]="t">{{ t }}</option> }</select></label>
          <label class="field">Fuel<select name="fuel" [(ngModel)]="m.fuelType"><option [ngValue]="null">Not set</option>@for (f of fuels; track f) { <option [ngValue]="f">{{ f }}</option> }</select></label>
          <label class="field">Seats<input name="seats" type="number" min="1" max="100" [(ngModel)]="m.seats" /></label>
          <label class="field">VIN / chassis<input name="vin" maxlength="17" [(ngModel)]="m.vin" /></label>
        </div>
        <div class="eyebrow">Tracker</div>
        <div class="grid">
          <label class="field">IMEI<input name="imei" inputmode="numeric" pattern="[0-9]{6,17}" [(ngModel)]="m.imei" placeholder="15 digits" /></label>
          <label class="field">SIM number<input name="sim" [(ngModel)]="m.sim" /></label>
          <label class="field">Device model<select name="dev" [(ngModel)]="m.deviceModel"><option [ngValue]="null">Not set</option>@for (d of devices; track d) { <option [ngValue]="d">{{ d }}</option> }</select></label>
          <label class="field">Service interval (km)<input name="svc" type="number" min="0" step="500" [(ngModel)]="m.serviceIntervalKm" placeholder="10000" /></label>
        </div>
        <p class="muted" style="margin:0;font-size:12px">Without an IMEI and make the vehicle stays a <b>draft</b> and can't be assigned.</p>
      </form>
      <div class="d-foot">
        <button type="button" class="btn" (click)="closed.emit()">Cancel</button>
        <span class="spacer"></span>
        <button type="submit" form="vehicleForm" class="btn primary" [disabled]="saving() || !m.registrationNo.trim()">{{ saving() ? 'Saving…' : edit() ? 'Save changes' : 'Save vehicle' }}</button>
      </div>
    </section>`,
  styles: ['.form{padding:20px 24px;display:flex;flex-direction:column;gap:14px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px}'],
})
export class VehicleFormDrawerComponent implements OnInit {
  private api = inject(FleetApi);
  private toast = inject(ToastService);
  edit = input<VehicleDetail | null>(null);
  closed = output<void>();
  saved = output<number>();

  readonly types = ['Car', 'Van', 'Bus', 'Truck', 'Pickup', 'Motorbike'];
  readonly fuels = ['Petrol', 'Diesel', 'CNG', 'Hybrid', 'Electric'];
  readonly devices = ['Teltonika FMB920', 'Queclink GV300', 'Jimi X3', 'Jimi tracker'];
  readonly maxYear = new Date().getFullYear() + 1;
  saving = signal(false);
  m: CreateVehicleData = { registrationNo: '', serviceIntervalKm: 10000 };

  ngOnInit(): void {
    const e = this.edit();
    if (e) {
      this.m = {
        registrationNo: e.live.plate, vehicleCode: e.live.vehicleCode, vin: e.vin, make: e.make, model: e.modelName, year: e.live.year,
        color: e.color, vehicleType: e.live.vehicleType, fuelType: e.fuelType, seats: e.seats, imei: e.tracker.imei, sim: e.tracker.sim,
        deviceModel: e.tracker.model, serviceIntervalKm: e.serviceIntervalKm,
      };
    }
  }

  @HostListener('document:keydown.escape') esc(): void { this.closed.emit(); }

  save(): void {
    if (!this.m.registrationNo.trim()) return;
    this.saving.set(true);
    const clean = Object.fromEntries(Object.entries(this.m).map(([k, v]) => [k, v === '' ? null : v])) as unknown as CreateVehicleData;
    const e = this.edit();
    const req: Observable<unknown> = e ? this.api.updateVehicle(e.live.id, clean) : this.api.createVehicle(clean);
    req.subscribe({
      next: (id: unknown) => { this.saving.set(false); this.toast.show(e ? 'Vehicle updated' : `${clean.registrationNo.toUpperCase()} added`); this.saved.emit(e ? e.live.id : (id as number)); },
      error: () => this.saving.set(false),
    });
  }
}
