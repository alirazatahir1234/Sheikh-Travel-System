import { ChangeDetectionStrategy, Component, DestroyRef, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { CargoApi } from '../core/cargo-api.service';
import { isPhone, money, packs } from '../core/cargo-format';
import { BiltyDetail } from '../core/cargo.models';
import { CargoDialogComponent } from '../shared/cargo-dialog.component';

/** The goods reached the receiver. Who took them is part of the record, so the name is needed. */
@Component({
  selector: 'cg-deliver',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CargoDialogComponent],
  template: `
    @let b = bilty();
    <cg-dialog title="Who received the goods?" [sub]="b.biltyNo + ', ' + packs(b.packageCount, b.packing) + ' for ' + b.receiverName + ', ' + b.destinationCity" go="Mark as delivered" [blocked]="!name().trim()"
      [busy]="saving()" [error]="error()" (submitted)="save()" (closed)="closed.emit()">
      <label class="field">Receiver's name<input maxlength="150" autocomplete="off" placeholder="Name of the person who took the goods" [value]="name()" (input)="name.set($any($event.target).value)" /></label>
      <label class="field"><span>Phone <i>(optional)</i></span><input inputmode="tel" maxlength="30" autocomplete="off" placeholder="0300 1234567" [value]="phone()" (input)="phone.set($any($event.target).value)" [attr.aria-invalid]="phoneProblem() ? 'true' : null" />
        @if (phoneProblem()) { <span class="err">Use digits only.</span> }</label>
      <label class="field"><span>Note <i>(optional)</i></span><input maxlength="500" autocomplete="off" placeholder="For example: 2 cartons were wet" [value]="note()" (input)="note.set($any($event.target).value)" /></label>
      @if (b.paymentTerm === 'ToPay' && b.freight > 0) { <div class="collect"><span>Collect freight from the receiver</span><b class="num">{{ money(b.freight, b.currencyCode) }}</b></div> }
    </cg-dialog>`,
  styleUrl: '../shared/cargo-steps.scss',
  styles: ['i { font-style: normal; font-weight: 500; color: var(--sg-muted); } .collect { padding: 14px 16px; border-radius: 12px; background: #FEF3C7; color: #7A3A0C; display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 4px 16px; font-size: 15px; font-weight: 600; } .collect b { font-size: 22px; font-weight: 800; }'],
})
export class DeliverDialog {
  private readonly api = inject(CargoApi);
  private readonly destroy = inject(DestroyRef);
  bilty = input.required<BiltyDetail>();
  readonly saved = output<void>();
  readonly closed = output<void>();
  readonly packs = packs; readonly money = money;
  readonly name = signal(''); readonly phone = signal(''); readonly note = signal('');
  readonly phoneProblem = signal(false);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);

  save(): void {
    const bad = !isPhone(this.phone());
    this.phoneProblem.set(bad);
    if (bad || !this.name().trim() || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    this.api.deliver(this.bilty().id, { receivedBy: this.name().trim(), phone: this.phone().trim() || null, note: this.note().trim() || null }).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: () => this.saved.emit(),
      error: (e) => { this.saving.set(false); this.error.set(apiErrorMessage(e, 'The delivery could not be saved.')); },
    });
  }
}
