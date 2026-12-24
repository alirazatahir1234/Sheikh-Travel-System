import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subject, catchError, debounceTime, map, of, startWith, switchMap } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { currencyLabel } from '../../../core/utils/currency-label';
import { IconComponent } from '../../fleet-v2/shared/icon.component';
import { CargoApi } from '../core/cargo-api.service';
import { kg, money, packs, parseAmount } from '../core/cargo-format';
import { CARGO_PERMISSIONS, CargoParty, FreightTerm, MAX_PACKAGES, PACKINGS, SEND_REASONS, SavedBilty, TERMS, TERM_ORDER } from '../core/cargo.models';
import { CargoTaskBarComponent } from '../shared/cargo-ui';
import { NewCustomerDialog } from './new-customer.dialog';

export interface BiltyDraft {
  sender: CargoParty | null; receiver: CargoParty | null;
  goods: string; count: string; packing: string; weight: string; value: string; reason: string;
  freight: string; term: FreightTerm;
}
export type DraftField = 'sender' | 'receiver' | 'goods' | 'count' | 'weight' | 'value' | 'freight';

/** What still stops each question. The API checks the same rules again. */
export function draftProblems(d: BiltyDraft): Partial<Record<DraftField, string>> {
  const e: Partial<Record<DraftField, string>> = {};
  const n = parseAmount(d.count), w = parseAmount(d.weight), v = parseAmount(d.value), f = parseAmount(d.freight);
  if (!d.sender) e.sender = 'Choose the sender.';
  if (!d.receiver) e.receiver = 'Choose the receiver.';
  if (!d.goods.trim()) e.goods = 'Enter what is being sent.';
  if (n == null || !Number.isInteger(n) || n < 1 || n > MAX_PACKAGES) e.count = `Enter a whole number from 1 to ${MAX_PACKAGES}.`;
  if (w == null || !(w > 0)) e.weight = 'Enter the weight in kg.';
  if (Number.isNaN(v)) e.value = 'Enter an amount, or leave it empty.';
  if (f == null || Number.isNaN(f)) e.freight = 'Enter the freight. Write 0 if there is none.';
  return e;
}
const STEP_FIELDS: DraftField[][] = [['sender'], ['receiver'], ['goods', 'count', 'weight', 'value'], ['freight'], []];

/** Five short questions, then the bilty has its number and every package its label. */
@Component({
  selector: 'cg-new-bilty',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, IconComponent, CargoTaskBarComponent, NewCustomerDialog],
  template: `
    <cg-task-bar title="New bilty" />
    <main class="steps-page">
      @if (saved(); as s) {
        <section class="panel done">
          <span class="done-mark"><sg-icon name="check" [size]="28" [stroke]="2.5" /></span>
          <div><h2 class="q">Bilty {{ s.biltyNo }} is saved</h2><p class="q-sub">{{ packLine() }} from {{ d().sender?.name }} to {{ d().receiver?.name }}.</p></div>
          <div class="stack">
            @if (canLoad) { <a class="btn primary" [routerLink]="['/cargo/load']" [queryParams]="{ bilty: s.id }"><sg-icon name="truck" />Load it on a vehicle</a> }
            <a class="btn" [routerLink]="['/cargo/print/bilty', s.id]" target="_blank"><sg-icon name="print" />Print bilty</a>
            <a class="btn" [routerLink]="['/cargo/print/labels', s.id]" target="_blank"><sg-icon name="box" />Print {{ labels() }}</a>
          </div>
          <a class="textlink" routerLink="/cargo">Back to all bilties</a>
        </section>
      } @else {
        <ol class="bar" aria-label="Steps">
          @for (label of stepNames; track label; let i = $index) {
            <li [class.on]="i < step()" [class.now]="i + 1 === step()" [attr.aria-current]="i + 1 === step() ? 'step' : null"><span aria-hidden="true"></span>{{ label }}</li>
          }
        </ol>
        <div class="cols">
          <section class="panel">
            @switch (step()) {
              @case (1) { <h2 class="q">Who is sending the goods?</h2> }
              @case (2) { <h2 class="q">Who will receive them?</h2> }
              @case (3) { <div><h2 class="q">What is being sent?</h2><p class="q-sub">Each package gets its own label and number.</p></div> }
              @case (4) { <h2 class="q">Who pays the freight?</h2> }
              @case (5) { <h2 class="q">Is everything right?</h2> }
            }

            @if (step() <= 2) {
              <label class="search"><sg-icon name="search" /><input type="search" aria-label="Search saved customers" placeholder="Search saved customers" [value]="search()" (input)="find($any($event.target).value)" /></label>
              @if (partyError(); as e) { <p class="err-line" role="alert">{{ e }}</p> }
              @else if (shownParties().length) {
                <div class="stack" role="radiogroup" [attr.aria-label]="step() === 1 ? 'Sender' : 'Receiver'">
                  @for (p of shownParties(); track p.id) {
                    <label class="opt" [class.on]="chosen()?.id === p.id">
                      <input type="radio" [name]="'party' + step()" [checked]="chosen()?.id === p.id" (change)="choose(p)" />
                      <span class="main"><span class="t">{{ p.name }}, {{ p.city }}</span><span class="s">{{ p.address || p.phone || 'No address saved' }}</span></span>
                    </label>
                  }
                </div>
              } @else if (parties()) {
                <p class="quiet">{{ search() ? 'No saved customer matches this name.' : 'No saved customers yet.' }}</p>
              }
              <button type="button" class="btn dashed" (click)="adding.set(true)"><sg-icon name="plus" />{{ step() === 1 ? 'Add a new sender' : 'Add a new receiver' }}</button>
            }

            @if (step() === 3) {
              <label class="field">Goods<input name="goods" maxlength="300" autocomplete="off" [ngModel]="d().goods" (ngModelChange)="set({ goods: $event })" [attr.aria-invalid]="shown().goods ? 'true' : null" />
                @if (shown().goods; as e) { <span class="err">{{ e }}</span> }</label>
              <div class="pair">
                <label class="field">How many packages<input name="count" inputmode="numeric" autocomplete="off" [ngModel]="d().count" (ngModelChange)="set({ count: $event })" [attr.aria-invalid]="shown().count ? 'true' : null" />
                  @if (shown().count; as e) { <span class="err">{{ e }}</span> }</label>
                <label class="field">Packing<select name="packing" [ngModel]="d().packing" (ngModelChange)="set({ packing: $event })">@for (x of packings; track x) { <option [value]="x">{{ x }}</option> }</select></label>
                <label class="field">Total weight, kg<input name="weight" inputmode="decimal" autocomplete="off" [ngModel]="d().weight" (ngModelChange)="set({ weight: $event })" [attr.aria-invalid]="shown().weight ? 'true' : null" />
                  @if (shown().weight; as e) { <span class="err">{{ e }}</span> }</label>
                <label class="field">Value of goods{{ unit() }}<input name="value" inputmode="decimal" autocomplete="off" [ngModel]="d().value" (ngModelChange)="set({ value: $event })" [attr.aria-invalid]="shown().value ? 'true' : null" />
                  @if (shown().value; as e) { <span class="err">{{ e }}</span> }</label>
              </div>
              <label class="field">Reason for sending<select name="reason" [ngModel]="d().reason" (ngModelChange)="set({ reason: $event })">@for (x of reasons; track x) { <option [value]="x">{{ x }}</option> }</select></label>
            }

            @if (step() === 4) {
              <label class="field">Freight{{ unit() }}<input name="freight" inputmode="decimal" autocomplete="off" [ngModel]="d().freight" (ngModelChange)="set({ freight: $event })" [attr.aria-invalid]="shown().freight ? 'true' : null" />
                @if (shown().freight; as e) { <span class="err">{{ e }}</span> }</label>
              <div class="stack" role="radiogroup" aria-label="Who pays">
                @for (t of termOrder; track t) {
                  <label class="opt" [class.on]="d().term === t"><input type="radio" name="term" [checked]="d().term === t" (change)="set({ term: t })" />
                    <span class="main"><span class="t">{{ terms[t].label }}</span><span class="s">{{ terms[t].hint }}</span></span></label>
                }
              </div>
            }

            @if (step() === 5) {
              <dl class="check-list">
                @for (r of review(); track r.k) { <div><dt>{{ r.k }}</dt><dd>{{ r.v }}</dd></div> }
              </dl>
            }

            @if (step() <= 2 && tried() && stepProblem(); as e) { <p class="err-line" role="alert">{{ e }}</p> }
            @if (error(); as e) { <p class="err-line" role="alert">{{ e }}</p> }
            <div class="feet">
              @if (step() > 1) { <button type="button" class="btn big" [disabled]="saving()" (click)="back()"><sg-icon name="chevronLeft" />Back</button> }
              <span class="spacer"></span>
              <button type="button" class="btn primary big" [disabled]="saving()" (click)="next()">{{ step() < 5 ? 'Next' : saving() ? 'Saving…' : 'Save bilty' }}</button>
            </div>
          </section>

          <aside class="side" aria-label="Bilty so far">
            <h2>Bilty so far</h2>
            <dl>
              <div><dt>Sender</dt><dd [class.none]="!d().sender">{{ d().sender ? person(d().sender) : 'Not yet' }}</dd></div>
              <div><dt>Receiver</dt><dd [class.none]="!d().receiver">{{ d().receiver ? person(d().receiver) : step() === 1 ? 'Next question' : 'Not yet' }}</dd></div>
              <div><dt>Goods</dt><dd [class.none]="!goodsReady()">{{ goodsReady() ? packLine() + ', ' + weightLine() : 'Not yet' }}</dd></div>
              <div><dt>Freight</dt><dd [class.none]="!freightReady()">{{ freightReady() ? freightLine() : 'Not yet' }}</dd></div>
            </dl>
          </aside>
        </div>
      }
    </main>
    @if (adding()) { <cg-new-customer [startName]="shownParties().length ? '' : search()" (saved)="added($event)" (closed)="adding.set(false)" /> }`,
  styleUrl: '../shared/cargo-steps.scss',
  styles: [`
    .bar { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 8px; }
    .bar li { display: flex; flex-direction: column; gap: 6px; font-size: 13px; font-weight: 600; color: var(--sg-muted); }
    .bar li span { height: 5px; border-radius: 3px; background: var(--sg-line-2); }
    .bar li.on span { background: var(--sg-primary); }
    .bar li.now { color: var(--sg-ink); }
    .side { background: var(--sg-surface-2); }
    .side h2 { margin: 0 0 14px; font-size: 15px; }
    .side dl { margin: 0; display: flex; flex-direction: column; gap: 14px; }
    .side dt { font-size: 12px; color: var(--sg-muted); }
    .side dd { margin: 2px 0 0; font-size: 15px; font-weight: 600; overflow-wrap: anywhere; }
    .side dd.none { color: var(--sg-muted); }
    .check-list { margin: 0; font-size: 15px; }
    .check-list div { display: flex; justify-content: space-between; gap: 16px; padding: 12px 0; border-bottom: 1px solid var(--sg-line-3); }
    .check-list dt { color: var(--sg-muted); }
    .check-list dd { margin: 0; font-weight: 600; text-align: right; overflow-wrap: anywhere; }
    @media (max-width: 640px) { .bar li { font-size: 11px; } .side { display: none; } }
  `],
})
export class NewBiltyPage {
  private readonly api = inject(CargoApi);
  private readonly destroy = inject(DestroyRef);
  readonly canLoad = inject(AuthService).hasPermission(CARGO_PERMISSIONS.loads);

  readonly stepNames = ['Sender', 'Receiver', 'Goods', 'Freight', 'Check'];
  readonly packings = PACKINGS; readonly reasons = SEND_REASONS; readonly terms = TERMS; readonly termOrder = TERM_ORDER;

  readonly step = signal(1);
  readonly tried = signal(false);
  readonly saving = signal(false);
  readonly saved = signal<SavedBilty | null>(null);
  readonly error = signal<string | null>(null);
  readonly d = signal<BiltyDraft>({
    sender: null, receiver: null, goods: '', count: '', packing: PACKINGS[0], weight: '', value: '', reason: SEND_REASONS[0], freight: '', term: 'ToPay',
  });
  readonly currency = signal<string | null>(null);
  readonly search = signal('');
  readonly parties = signal<CargoParty[] | null>(null);
  readonly partyError = signal<string | null>(null);
  readonly adding = signal(false);
  private readonly search$ = new Subject<string>();
  /** One per form, so pressing Save twice, or again after a lost answer, still makes one bilty. */
  private readonly requestId = crypto.randomUUID();

  readonly problems = computed(() => draftProblems(this.d()));
  readonly shown = computed(() => (this.tried() ? this.problems() : {}) as Partial<Record<DraftField, string>>);
  readonly stepProblem = computed(() => STEP_FIELDS[this.step() - 1].map((f) => this.problems()[f]).find(Boolean) ?? null);
  readonly chosen = computed(() => (this.step() === 1 ? this.d().sender : this.d().receiver));
  /** The sender cannot be the receiver; the one already chosen stays in sight while searching. */
  readonly shownParties = computed(() => {
    const other = this.step() === 1 ? this.d().receiver : this.d().sender, chosen = this.chosen();
    const list = (this.parties() ?? []).filter((p) => p.id !== other?.id && p.id !== chosen?.id).slice(0, chosen ? 5 : 6);
    return chosen ? [chosen, ...list] : list;
  });

  readonly unit = computed(() => (this.currency() ? `, ${currencyLabel(this.currency())}` : ''));
  readonly packLine = computed(() => packs(parseAmount(this.d().count) || 0, this.d().packing));
  readonly weightLine = computed(() => kg(parseAmount(this.d().weight) || 0));
  readonly labels = computed(() => { const n = parseAmount(this.d().count) || 0; return n === 1 ? '1 package label' : `${n} package labels`; });
  readonly goodsReady = computed(() => { const e = this.problems(); return !e.goods && !e.count && !e.weight; });
  readonly freightReady = computed(() => !this.problems().freight);
  readonly freightLine = computed(() => `${money(parseAmount(this.d().freight), this.currency())}, ${TERMS[this.d().term].label.toLowerCase()}`);
  readonly review = computed(() => {
    const d = this.d(), value = parseAmount(d.value);
    return [
      { k: 'Sender', v: this.person(d.sender) }, { k: 'Receiver', v: this.person(d.receiver) }, { k: 'Goods', v: d.goods.trim() },
      { k: 'Packages', v: this.packLine() }, { k: 'Weight', v: this.weightLine() },
      { k: 'Value', v: value == null ? 'Not entered' : money(value, this.currency()) }, { k: 'Reason', v: d.reason }, { k: 'Freight', v: this.freightLine() },
    ];
  });

  constructor() {
    this.api.company().pipe(catchError(() => of(null)), takeUntilDestroyed()).subscribe((c) => this.currency.set(c?.currencyCode ?? null));
    this.search$.pipe(
      debounceTime(250), startWith(''),
      switchMap((text) => this.api.parties(text.trim()).pipe(
        map((list) => ({ list, error: null as string | null })),
        catchError((e) => of({ list: null, error: apiErrorMessage(e, 'The customers could not be loaded.') })),
      )),
      takeUntilDestroyed(),
    ).subscribe((r) => { this.partyError.set(r.error); if (r.list) this.parties.set(r.list); });
  }

  person(p: CargoParty | null): string { return p ? `${p.name}, ${p.city}` : ''; }
  set(change: Partial<BiltyDraft>): void { this.d.update((d) => ({ ...d, ...change })); }
  find(text: string): void { this.search.set(text); this.search$.next(text); }
  choose(p: CargoParty): void { this.set(this.step() === 1 ? { sender: p } : { receiver: p }); }

  /** The new customer is the answer to this question, and is found in the list from now on. */
  added(p: CargoParty): void { this.adding.set(false); this.choose(p); this.find(''); }

  back(): void { this.move(this.step() - 1); }
  next(): void {
    if (this.stepProblem()) { this.tried.set(true); return; }
    if (this.step() < 5) this.move(this.step() + 1); else this.save();
  }

  private move(step: number): void {
    this.step.set(step);
    this.tried.set(false);
    this.error.set(null);
    if (this.search()) this.find('');
  }

  private save(): void {
    const d = this.d();
    if (this.saving() || !d.sender || !d.receiver) return;
    this.saving.set(true);
    this.error.set(null);
    this.api.createBilty(this.requestId, {
      senderId: d.sender.id, receiverId: d.receiver.id, goods: d.goods.trim(), packing: d.packing, packageCount: parseAmount(d.count)!,
      weightKg: parseAmount(d.weight)!, goodsValue: parseAmount(d.value), reason: d.reason, freight: parseAmount(d.freight)!, paymentTerm: d.term,
    }).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: (s) => { this.saving.set(false); this.saved.set(s); },
      error: (e) => { this.saving.set(false); this.error.set(apiErrorMessage(e, 'The bilty could not be saved.')); },
    });
  }
}
