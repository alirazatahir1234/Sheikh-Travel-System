import { ChangeDetectionStrategy, Component, OnInit, computed, input, output, signal } from '@angular/core';
import { parseAmount } from '../core/cargo-format';
import { MAX_PAYLOAD } from '../core/cargo.models';
import { CargoDialogComponent } from '../shared/cargo-dialog.component';

/** What a vehicle can carry. It is stored with its first load, and not asked again after that. */
@Component({
  selector: 'cg-payload',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CargoDialogComponent],
  template: `
    <cg-dialog [title]="'How much can ' + plate() + ' carry?'" sub="Asked only once for each vehicle. It stops anyone loading too much." go="Save and continue" [blocked]="!valid()" (submitted)="saved.emit(kg()!)" (closed)="closed.emit()">
      <label class="field">Most weight, in kg<input class="kg" inputmode="decimal" autocomplete="off" [value]="text()" (input)="text.set($any($event.target).value)" [attr.aria-invalid]="tooMuch() ? 'true' : null" />
        @if (tooMuch()) { <span class="err">Enter at most {{ max }} kg.</span> }</label>
      <p class="note">It is in the vehicle papers. You can change it later on the vehicle page.</p>
    </cg-dialog>`,
  styleUrl: '../shared/cargo-steps.scss',
  styles: ['.field .kg { height: 60px; font-size: 26px; font-weight: 700; } .note { margin: 0; padding: 12px 14px; border-radius: 10px; background: var(--sg-surface-2); border: 1px solid var(--sg-line); font-size: 14px; }'],
})
export class PayloadDialog implements OnInit {
  plate = input.required<string>();
  start = input<number | null>(null);
  readonly saved = output<number>();
  readonly closed = output<void>();
  readonly max = MAX_PAYLOAD.toLocaleString('en-US');
  readonly text = signal('');
  readonly kg = computed(() => parseAmount(this.text()));
  readonly tooMuch = computed(() => (this.kg() ?? 0) > MAX_PAYLOAD);
  readonly valid = computed(() => (this.kg() ?? 0) > 0 && !this.tooMuch());
  ngOnInit(): void { this.text.set(this.start() == null ? '' : String(this.start())); }
}
