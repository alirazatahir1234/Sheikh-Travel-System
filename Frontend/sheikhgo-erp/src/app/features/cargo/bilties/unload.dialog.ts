import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { catchError, of } from 'rxjs';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { freshness } from '../../../modules/ai/shared/ai-vehicle-card/ai-vehicle-card.util';
import { CargoApi } from '../core/cargo-api.service';
import { agoWords, bilties, capital, kg, onBoard, packs, shortAddress } from '../core/cargo-format';
import { BiltyDetail, CargoPlace, CargoPosition, LoadBilty, UnloadInput } from '../core/cargo.models';
import { CargoDialogComponent } from '../shared/cargo-dialog.component';

export type UnloadAt = 'vehicle' | 'other' | CargoPlace;

/** Where the goods wait now, as the API wants it; null while the place has no name yet. */
export function unloadPlace(at: UnloadAt | null, typed: string, position: CargoPosition | null): Omit<UnloadInput, 'biltyIds'> | null {
  const none = { atVehicle: false, latitude: null, longitude: null };
  if (at && typeof at === 'object') return { place: at.place, atVehicle: false, latitude: at.latitude, longitude: at.longitude };
  const place = (at === 'vehicle' ? shortAddress(position?.address) : '') || typed.trim();
  return !at || !place ? null : at === 'vehicle' ? { ...none, place, atVehicle: true } : { ...none, place };
}

/** Takes goods off before their own city. They wait at that place for another vehicle. */
@Component({
  selector: 'cg-unload',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CargoDialogComponent],
  template: `
    <cg-dialog [title]="'Take goods off ' + bilty().vehicle!.vehiclePlate" sub="They wait at this place until you load them on another vehicle." [go]="chosen().size ? 'Take off ' + count(chosen().size) : 'Choose a bilty'"
      [blocked]="!chosen().size || !where()" [busy]="saving()" [error]="error()" (submitted)="save()" (closed)="closed.emit()">
      <fieldset><legend>What comes off?</legend>
        @for (g of goods(); track g.id) {
          <label class="opt" [class.on]="chosen().has(g.id)"><input type="checkbox" [checked]="chosen().has(g.id)" (change)="toggle(g.id)" />
            <span class="main"><span class="t">{{ g.biltyNo }} to {{ g.destinationCity }}</span><span class="s">{{ packs(g.packageCount, g.packing) }}, {{ kg(g.weightKg) }}</span></span></label>
        }
        @if (partial()) { <p class="muted">The other goods on this vehicle could not be read. You can still take this bilty off.</p> }
      </fieldset>
      <fieldset><legend>Where is this?</legend>
        @if (position(); as p) {
          <label class="opt" [class.on]="at() === 'vehicle'"><input type="radio" name="place" [checked]="at() === 'vehicle'" (change)="at.set('vehicle')" />
            <span class="main"><span class="t">{{ live() ? 'Where the vehicle is now' : 'Where the vehicle was last seen' }}</span><span class="s">{{ seen(p) }}</span></span></label>
        }
        @for (s of places(); track s.place) {
          <label class="opt" [class.on]="at() === s"><input type="radio" name="place" [checked]="at() === s" (change)="at.set(s)" /><span class="main"><span class="t">{{ s.place }}</span><span class="s">Used before</span></span></label>
        }
        <label class="opt" [class.on]="at() === 'other'"><input type="radio" name="place" [checked]="at() === 'other'" (change)="at.set('other')" /><span class="main"><span class="t">Another place</span></span></label>
      </fieldset>
      @if (needsName()) { <label class="field">Name of the place<input maxlength="300" autocomplete="off" placeholder="Hyderabad yard" [value]="typed()" (input)="typed.set($any($event.target).value)" /></label> }
    </cg-dialog>`,
  styleUrl: '../shared/cargo-steps.scss',
  styles: ['fieldset { margin: 0; padding: 0; border: 0; min-width: 0; display: flex; flex-direction: column; gap: 8px; } legend { padding: 0 0 8px; font-size: 14px; font-weight: 600; } .opt { min-height: 56px; padding: 10px 16px; } fieldset p { margin: 0; font-size: 13px; }'],
})
export class UnloadDialog implements OnInit {
  private readonly api = inject(CargoApi);
  private readonly destroy = inject(DestroyRef);
  bilty = input.required<BiltyDetail>();
  now = input(new Date());
  readonly saved = output<void>();
  readonly closed = output<void>();
  readonly packs = packs; readonly kg = kg; readonly count = bilties;

  readonly goods = signal<Pick<LoadBilty, 'id' | 'biltyNo' | 'destinationCity' | 'packageCount' | 'packing' | 'weightKg'>[]>([]);
  readonly partial = signal(false);
  readonly chosen = signal<ReadonlySet<number>>(new Set());
  readonly places = signal<CargoPlace[]>([]);
  readonly at = signal<UnloadAt | null>(null);
  readonly typed = signal('');
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);

  readonly position = computed(() => this.bilty().vehicle?.position ?? null);
  readonly live = computed(() => freshness(this.position()?.fixAt, this.now()) === 'Live');
  /** The vehicle's place has no name when its tracker sent no address. */
  readonly needsName = computed(() => this.at() === 'other' || (this.at() === 'vehicle' && !shortAddress(this.position()?.address)));
  readonly where = computed(() => unloadPlace(this.at(), this.typed(), this.position()));

  ngOnInit(): void {
    const b = this.bilty();
    this.goods.set([b]);
    this.chosen.set(new Set([b.id]));
    // An old position is offered but not chosen for them: the vehicle may be somewhere else by now.
    if (this.live()) this.at.set('vehicle');
    this.api.load(b.vehicle!.loadId).pipe(catchError(() => of(null)), takeUntilDestroyed(this.destroy)).subscribe((l) => {
      if (l) this.goods.set([b, ...onBoard(l).filter((x) => x.id !== b.id)]); else this.partial.set(true);
    });
    this.api.places().pipe(catchError(() => of([])), takeUntilDestroyed(this.destroy)).subscribe((list) => {
      this.places.set(list.slice(0, 3));
      // With nothing else to choose from, only the name is asked.
      if (!list.length && !this.position() && !this.at()) this.at.set('other');
    });
  }

  seen(p: CargoPosition): string { const near = shortAddress(p.address), ago = agoWords(p.fixAt, this.now()); return near ? `Near ${near}, ${ago}` : capital(ago); }
  toggle(id: number): void { this.chosen.update((s) => { const next = new Set(s); if (!next.delete(id)) next.add(id); return next; }); }

  save(): void {
    const where = this.where();
    if (!where || !this.chosen().size || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    this.api.unload(this.bilty().vehicle!.loadId, { biltyIds: [...this.chosen()], ...where }).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: () => this.saved.emit(),
      error: (e) => { this.saving.set(false); this.error.set(apiErrorMessage(e, 'The goods could not be taken off.')); },
    });
  }
}
