import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { CargoApi } from '../core/cargo-api.service';
import { isPhone, parseAmount } from '../core/cargo-format';
import { CargoVehicle, CargoVehicleInput, MAX_PAYLOAD, OWN_VEHICLE_TYPES } from '../core/cargo.models';
import { CargoDialogComponent } from '../shared/cargo-dialog.component';

/** One vehicle of the company's own list: a new one, or a change to one that is there. */
@Component({
  selector: 'cg-vehicle',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CargoDialogComponent],
  template: `
    @if (stopping()) {
      <cg-dialog [title]="'Stop using ' + vehicle()!.plate + '?'" sub="It leaves your list. Its old trips stay in the record, and you can add it again later." go="Stop using it" [danger]="true" [busy]="saving()" [error]="error()" (submitted)="stop()" (closed)="keep()" />
    } @else {
      <cg-dialog [title]="vehicle() ? 'Edit ' + vehicle()!.plate : 'Add a vehicle'" [sub]="vehicle() ? '' : 'You can load bilties on it straight away.'" go="Save vehicle" [blocked]="!ready()" [busy]="saving()" [error]="error()" (submitted)="save()" (closed)="closed.emit()">
        <div class="pair">
          <label class="field">Vehicle number<input maxlength="20" autocomplete="off" autocapitalize="characters" placeholder="LEC-7733" [value]="plate()" (input)="plate.set($any($event.target).value)" /></label>
          <label class="field">Type<select (change)="type.set($any($event.target).value)">@for (t of types(); track t) { <option [value]="t" [selected]="t === type()">{{ t }}</option> }</select></label>
        </div>
        <label class="field">Most weight it can carry, in kg<input inputmode="decimal" autocomplete="off" placeholder="9,000" [value]="weight()" (input)="weight.set($any($event.target).value)" [attr.aria-invalid]="tooMuch() ? 'true' : null" />
          @if (tooMuch()) { <span class="err">Enter at most {{ max }} kg.</span> }</label>
        <div class="pair">
          <label class="field"><span>Usual driver <i>(optional)</i></span><input maxlength="150" autocomplete="off" [value]="driver()" (input)="driver.set($any($event.target).value)" [attr.aria-invalid]="problem() === 'name' ? 'true' : null" />
            @if (problem() === 'name') { <span class="err">Write the driver's name as well.</span> }</label>
          <label class="field"><span>Driver's phone <i>(optional)</i></span><input inputmode="tel" maxlength="30" autocomplete="off" placeholder="0300 1234567" [value]="phone()" (input)="phone.set($any($event.target).value)" [attr.aria-invalid]="problem() === 'phone' ? 'true' : null" />
            @if (problem() === 'phone') { <span class="err">Use digits only.</span> }</label>
        </div>
        @if (vehicle(); as v) {
          @if (v.busyLoadId) { <p class="muted">It is carrying goods now. Take them off before you stop using it.</p> }
          @else { <button type="button" class="stop" [disabled]="saving()" (click)="askStop()">Stop using this vehicle</button> }
        }
      </cg-dialog>
    }`,
  styleUrl: '../shared/cargo-steps.scss',
  styles: ['i { font-style: normal; font-weight: 500; color: var(--sg-muted); } p { margin: 0; font-size: 14px; } .stop { align-self: flex-start; min-height: 44px; padding: 0; border: 0; background: transparent; color: var(--bad-fg); font: inherit; font-size: 14px; font-weight: 600; text-decoration: underline; cursor: pointer; }'],
})
export class VehicleDialog implements OnInit {
  private readonly api = inject(CargoApi);
  private readonly destroy = inject(DestroyRef);
  /** The vehicle to change; without one, a new vehicle is added. */
  vehicle = input<CargoVehicle | null>(null);
  /** The id of the vehicle that was saved, or null when it left the list. */
  readonly saved = output<number | null>();
  readonly closed = output<void>();

  readonly max = MAX_PAYLOAD.toLocaleString('en-US');
  readonly plate = signal(''); readonly type = signal<string>('Truck'); readonly weight = signal(''); readonly driver = signal(''); readonly phone = signal('');
  readonly problem = signal<'name' | 'phone' | null>(null);
  readonly stopping = signal(false);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  private readonly kg = computed(() => parseAmount(this.weight()));
  readonly tooMuch = computed(() => (this.kg() ?? 0) > MAX_PAYLOAD);
  readonly ready = computed(() => /[a-z0-9]/i.test(this.plate()) && (this.kg() ?? 0) > 0 && !this.tooMuch());
  /** A type written elsewhere stays as it is until another one is chosen. */
  readonly types = computed(() => { const own = this.vehicle()?.vehicleType, list: readonly string[] = OWN_VEHICLE_TYPES; return own && !list.includes(own) ? [own, ...list] : list; });

  ngOnInit(): void {
    const v = this.vehicle();
    if (!v) return;
    this.plate.set(v.plate);
    this.type.set(v.vehicleType || 'Other');
    this.weight.set(v.payloadKg == null ? '' : v.payloadKg.toLocaleString('en-US'));
    this.driver.set(v.driverName ?? '');
    this.phone.set(v.driverPhone ?? '');
  }

  save(): void {
    const name = this.driver().trim(), phone = this.phone().trim();
    this.problem.set(!isPhone(phone) ? 'phone' : phone && !name ? 'name' : null);
    if (this.problem() || !this.ready() || this.saving()) return;
    const v = this.vehicle();
    const body: CargoVehicleInput = { plate: this.plate().trim(), vehicleType: this.type(), payloadKg: this.kg()!, driver: name ? { name, phone: phone || null } : null };
    this.start();
    const fail = (e: unknown) => this.fail(e, 'The vehicle could not be saved.');
    if (v) this.api.updateVehicle(v.vehicleId, body).pipe(takeUntilDestroyed(this.destroy)).subscribe({ next: () => this.saved.emit(v.vehicleId), error: fail });
    else this.api.createVehicle(body).pipe(takeUntilDestroyed(this.destroy)).subscribe({ next: (r) => this.saved.emit(r.id), error: fail });
  }

  askStop(): void { this.error.set(null); this.stopping.set(true); }
  keep(): void { this.error.set(null); this.stopping.set(false); }
  stop(): void {
    if (this.saving()) return;
    this.start();
    this.api.stopVehicle(this.vehicle()!.vehicleId).pipe(takeUntilDestroyed(this.destroy)).subscribe({ next: () => this.saved.emit(null), error: (e) => this.fail(e, 'The vehicle could not be taken off the list.') });
  }

  private start(): void { this.saving.set(true); this.error.set(null); }
  private fail(e: unknown, text: string): void { this.saving.set(false); this.error.set(apiErrorMessage(e, text)); }
}
