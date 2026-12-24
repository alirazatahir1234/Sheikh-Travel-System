import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, catchError, map, of, switchMap, timer } from 'rxjs';
import { PlaceSearchService, PlaceSuggestion } from '../../../core/services/place-search.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { IconComponent } from '../../fleet-v2/shared/icon.component';
import { CargoApi } from '../core/cargo-api.service';
import { isPhone } from '../core/cargo-format';
import { cargoProducts } from '../core/cargo-products';
import { CargoParty } from '../core/cargo.models';
import { CargoDialogComponent } from '../shared/cargo-dialog.component';

type PlaceField = 'city' | 'address';
/** A place chosen from the map search. `text` is what it wrote into the field: once that is gone, so is the place. */
interface PickedPlace { field: PlaceField; text: string; label: string; lat: number; lng: number; }

/** What a chosen place writes into its field: a city its name, an address everything before the city. */
export function placeText(label: string, field: PlaceField, city: string): string {
  const parts = label.split(',').map((x) => x.trim()).filter(Boolean);
  if (field === 'city') return parts[0] ?? label;
  const at = city.trim() ? parts.findIndex((p) => p.toLowerCase().includes(city.trim().toLowerCase())) : -1;
  return parts.slice(0, at > 0 ? at : 1).join(', ');
}

/** A sender or receiver, saved for next time. A place picked from the list gives the bilty its km left and arrival time. */
@Component({
  selector: 'cg-new-customer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CargoDialogComponent, IconComponent],
  template: `
    <cg-dialog title="Add a new customer" sub="Saved for next time, as a sender or a receiver." go="Save and use" [blocked]="!name().trim() || !city().trim()" [busy]="saving()" [error]="error()"
      [hold]="found().length > 0" (escaped)="hide()" (submitted)="save()" (closed)="closed.emit()">
      <label class="field">Name or company<input maxlength="200" autocomplete="off" [value]="name()" (input)="name.set($any($event.target).value)" /></label>
      <div class="pair">
        <label class="field">Phone<input inputmode="tel" maxlength="30" autocomplete="off" placeholder="0300 1234567" [value]="phone()" (input)="phone.set($any($event.target).value)" [attr.aria-invalid]="phoneProblem() ? 'true' : null" />
          @if (phoneProblem()) { <span class="err">Use digits only.</span> }</label>
        <label class="field">City<input maxlength="100" autocomplete="off" [value]="city()" (input)="type('city', $any($event.target).value)" /></label>
      </div>
      <label class="field"><span>Address <i>(optional)</i></span><input maxlength="300" autocomplete="off" placeholder="Shop, street, area" [value]="address()" (input)="type('address', $any($event.target).value)" /></label>
      @if (found().length) {
        <div class="places">
          <ul aria-label="Places on the map">@for (p of found(); track $index) { <li><button type="button" (click)="pick(p)"><sg-icon name="map" [size]="16" />{{ p.label }}</button></li> }</ul>
          <small>© <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap contributors</a> | Powered by <a href="https://www.geoapify.com/" target="_blank" rel="noopener">Geoapify</a></small>
        </div>
      }
      @if (place(); as p) { <p class="on-map"><sg-icon name="check" [size]="16" [stroke]="2.5" /><span>On the map: {{ p.label }}</span><button type="button" (click)="place.set(null)">Remove</button></p> }
      @else if (canSearch && tracked()) { <p class="tip">Pick the city or address from the list to see km left and arrival time.</p> }
      <label class="field"><span>NTN <i>(optional)</i></span><input maxlength="30" autocomplete="off" placeholder="Only if they want it on the bilty" [value]="ntn()" (input)="ntn.set($any($event.target).value)" /></label>
    </cg-dialog>`,
  styleUrl: '../shared/cargo-steps.scss',
  styles: [`
    i { font-style: normal; font-weight: 500; color: var(--sg-muted); }
    .places { border: 1px solid var(--sg-line-2); border-radius: 10px; overflow: hidden; } .places ul { list-style: none; margin: 0; padding: 0; } .places li + li { border-top: 1px solid var(--sg-line-3); }
    .places button { width: 100%; min-height: 44px; padding: 8px 12px; border: 0; background: transparent; color: var(--sg-ink); font: inherit; font-size: 14px; text-align: left; display: flex; align-items: center; gap: 10px; cursor: pointer; } .places button:hover, .places button:focus-visible { background: var(--sg-selected); }
    .places small { display: block; padding: 6px 12px; border-top: 1px solid var(--sg-line-3); color: var(--sg-muted); }
    .on-map, .tip { margin: 0; font-size: 13px; color: var(--sg-muted); } .on-map { display: flex; align-items: center; gap: 8px; color: var(--ok-fg); } .on-map span { flex: 1; min-width: 0; } .on-map button { min-height: 44px; padding: 0 6px; border: 0; background: transparent; color: var(--sg-primary); font: inherit; font-weight: 600; cursor: pointer; }
  `],
})
export class NewCustomerDialog implements OnInit {
  private readonly api = inject(CargoApi);
  private readonly search = inject(PlaceSearchService);
  private readonly destroy = inject(DestroyRef);

  /** What was searched for without a match, so it is not typed twice. */
  startName = input('');
  readonly saved = output<CargoParty>();
  readonly closed = output<void>();

  readonly name = signal(''); readonly phone = signal(''); readonly city = signal(''); readonly address = signal(''); readonly ntn = signal('');
  readonly place = signal<PickedPlace | null>(null);
  readonly found = signal<PlaceSuggestion[]>([]);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly phoneProblem = signal(false);
  readonly canSearch = this.search.available;
  readonly tracked = cargoProducts().tracked;
  private field: PlaceField = 'city';
  private readonly typed$ = new Subject<string>();

  constructor() {
    this.typed$.pipe(
      switchMap((text) => (text.length < 3 ? of([]) : timer(350).pipe(switchMap(() => this.search.search(text)), map((list) => list.slice(0, 4)), catchError(() => of([]))))),
      takeUntilDestroyed(),
    ).subscribe((list) => this.found.set(list));
  }
  ngOnInit(): void { this.name.set(this.startName().trim()); }

  type(field: PlaceField, text: string): void {
    const p = this.place();
    this.field = field;
    this[field].set(text);
    // A place stands for the text it wrote; another city moves an address as well.
    if (p && (p.field === field ? !text.toLowerCase().includes(p.text.toLowerCase()) : field === 'city')) this.place.set(null);
    this.found.set([]);
    if (this.canSearch) this.typed$.next(field === 'city' || !text.trim() ? text.trim() : [text.trim(), this.city().trim()].filter(Boolean).join(', '));
  }
  pick(s: PlaceSuggestion): void {
    const text = placeText(s.label, this.field, this.city());
    this[this.field].set(text);
    this.place.set({ field: this.field, text, label: s.label, lat: s.lat, lng: s.lng });
    this.hide();
  }
  /** Escape closes the list first, the dialog after that. */
  hide(): void { this.typed$.next(''); }

  save(): void {
    const bad = !isPhone(this.phone());
    this.phoneProblem.set(bad);
    if (bad || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    const p = this.place(), or = (t: string) => t.trim() || null;
    this.api.createParty({
      name: this.name().trim(), phone: or(this.phone()), city: this.city().trim(), address: or(this.address()), ntn: or(this.ntn()), latitude: p?.lat ?? null, longitude: p?.lng ?? null,
    }).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: (party) => this.saved.emit(party),
      error: (e) => { this.saving.set(false); this.error.set(apiErrorMessage(e, 'The customer could not be saved.')); },
    });
  }
}
