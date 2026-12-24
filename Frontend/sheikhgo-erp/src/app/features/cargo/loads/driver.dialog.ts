import { ChangeDetectionStrategy, Component, OnInit, computed, input, output, signal } from '@angular/core';
import { isPhone } from '../core/cargo-format';
import { CargoDriver, CargoVehicle } from '../core/cargo.models';
import { CargoDialogComponent } from '../shared/cargo-dialog.component';

interface Choice { driver: CargoDriver; usual: boolean; sub: string; }
const same = (a: CargoDriver, b: CargoDriver) => a.name === b.name && (a.phone ?? '') === (b.phone ?? '');

/** The vehicle's usual driver first, then the usual drivers of the other vehicles that are free. */
export function driverChoices(vehicle: CargoVehicle, free: CargoVehicle[]): Choice[] {
  const list: Choice[] = [];
  for (const v of [vehicle, ...free.filter((x) => x.vehicleId !== vehicle.vehicleId)]) {
    if (!v.driverName) continue;
    const driver = { name: v.driverName, phone: v.driverPhone }, usual = v === vehicle;
    if (!list.some((c) => same(c.driver, driver))) list.push({ driver, usual, sub: [usual ? 'Usual driver' : `Usually on ${v.plate}`, v.driverPhone].filter(Boolean).join(', ') });
  }
  return list;
}

/** Who drives this one trip. */
@Component({
  selector: 'cg-driver',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CargoDialogComponent],
  template: `
    <cg-dialog [title]="'Who is driving ' + vehicle().plate + '?'" [sub]="vehicle().driverName ? 'Only for this trip. The usual driver stays the same.' : 'Only for this trip.'" go="Use this driver" [blocked]="at() === null && !name().trim()" (submitted)="use()" (closed)="closed.emit()">
      @if (choices().length) {
        <div class="stack" role="radiogroup" aria-label="Driver">
          @for (c of choices(); track $index) {
            <label class="opt" [class.on]="at() === $index"><input type="radio" name="who" [checked]="at() === $index" (change)="at.set($index)" /><span class="main"><span class="t">{{ c.driver.name }}</span><span class="s">{{ c.sub }}</span></span></label>
          }
          <label class="opt" [class.on]="at() === null"><input type="radio" name="who" [checked]="at() === null" (change)="at.set(null)" /><span class="main"><span class="t">Another driver</span></span></label>
        </div>
      }
      @if (at() === null) {
        <div class="pair">
          <label class="field">Name<input maxlength="150" autocomplete="off" [value]="name()" (input)="name.set($any($event.target).value)" /></label>
          <label class="field">Phone<input inputmode="tel" maxlength="30" autocomplete="off" placeholder="0300 1234567" [value]="phone()" (input)="phone.set($any($event.target).value)" [attr.aria-invalid]="phoneProblem() ? 'true' : null" />
            @if (phoneProblem()) { <span class="err">Use digits only.</span> }</label>
        </div>
      }
    </cg-dialog>`,
  styleUrl: '../shared/cargo-steps.scss',
  styles: ['.stack { gap: 8px; } .opt { min-height: 56px; padding: 10px 16px; }'],
})
export class DriverDialog implements OnInit {
  vehicle = input.required<CargoVehicle>();
  free = input<CargoVehicle[]>([]);
  /** Who was chosen for this trip before; null is the usual driver. */
  current = input<CargoDriver | null>(null);
  /** The driver of this trip, or null for the usual one. */
  readonly chosen = output<CargoDriver | null>();
  readonly closed = output<void>();

  readonly choices = computed(() => driverChoices(this.vehicle(), this.free()));
  /** The chosen row; null is "Another driver". */
  readonly at = signal<number | null>(0);
  readonly name = signal(''); readonly phone = signal('');
  readonly phoneProblem = signal(false);

  ngOnInit(): void {
    const c = this.current(), i = c ? this.choices().findIndex((x) => same(x.driver, c)) : this.choices().length ? 0 : -1;
    this.at.set(i < 0 ? null : i);
    if (c && i < 0) { this.name.set(c.name); this.phone.set(c.phone ?? ''); }
  }
  use(): void {
    const at = this.at();
    if (at !== null) { const c = this.choices()[at]; this.chosen.emit(c.usual ? null : c.driver); return; }
    this.phoneProblem.set(!isPhone(this.phone()));
    if (!this.phoneProblem() && this.name().trim()) this.chosen.emit({ name: this.name().trim(), phone: this.phone().trim() || null });
  }
}
