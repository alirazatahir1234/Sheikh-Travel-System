import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { CargoApi } from '../core/cargo-api.service';
import { packs } from '../core/cargo-format';
import { BiltyDetail, CANCEL_REASONS } from '../core/cargo.models';
import { CargoDialogComponent } from '../shared/cargo-dialog.component';

@Component({
  selector: 'cg-cancel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CargoDialogComponent],
  template: `
    @let b = bilty();
    <cg-dialog [title]="'Cancel ' + b.biltyNo + '?'" [sub]="packs(b.packageCount, b.packing) + ', ' + b.senderName + ', ' + b.originCity + ' to ' + b.destinationCity + '. A cancelled bilty stays in the record and cannot be opened again.'"
      go="Cancel bilty" back="Keep the bilty" [danger]="true" [blocked]="!reason()" [busy]="saving()" [error]="error()" (submitted)="save()" (closed)="closed.emit()">
      <fieldset><legend>Why?</legend>
        @for (r of reasons; track r) { <label class="opt" [class.on]="picked() === r"><input type="radio" name="why" [checked]="picked() === r" (change)="picked.set(r)" /><span class="main"><span class="t">{{ r }}</span></span></label> }
      </fieldset>
      @if (picked() === other) { <label class="field">Reason<input maxlength="300" autocomplete="off" [value]="text()" (input)="text.set($any($event.target).value)" /></label> }
    </cg-dialog>`,
  styleUrl: '../shared/cargo-steps.scss',
  styles: ['fieldset { margin: 0; padding: 0; border: 0; min-width: 0; display: flex; flex-direction: column; gap: 8px; } legend { padding: 0 0 8px; font-size: 14px; font-weight: 600; } .opt { min-height: 56px; padding: 10px 16px; }'],
})
export class CancelDialog {
  private readonly api = inject(CargoApi);
  private readonly destroy = inject(DestroyRef);
  bilty = input.required<BiltyDetail>();
  readonly saved = output<void>();
  readonly closed = output<void>();
  readonly packs = packs;
  readonly other = 'Another reason';
  readonly reasons: readonly string[] = [...CANCEL_REASONS, this.other];
  readonly picked = signal<string>(CANCEL_REASONS[0]);
  readonly text = signal('');
  readonly reason = computed(() => (this.picked() === this.other ? this.text().trim() : this.picked()));
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);

  save(): void {
    if (!this.reason() || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    this.api.cancelBilty(this.bilty().id, this.reason()).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: () => this.saved.emit(),
      error: (e) => { this.saving.set(false); this.error.set(apiErrorMessage(e, 'The bilty could not be cancelled.')); },
    });
  }
}
