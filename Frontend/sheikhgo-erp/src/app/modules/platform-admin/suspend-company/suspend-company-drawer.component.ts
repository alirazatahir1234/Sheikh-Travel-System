import { ChangeDetectionStrategy, Component, effect, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatIconModule } from '@angular/material/icon';
import { UiDrawerComponent } from '../../../shared/components/ui/drawer/ui-drawer.component';

/** Preset reasons keep the audit trail readable; "Other" asks for free text. */
const PRESETS = [
  'Payment overdue',
  'Requested by the customer',
  'Contract ended',
  'Security concern'
] as const;

/**
 * Asks why a company (or several) is being suspended before anything is sent.
 * The reason is stored on the tenant and written to the audit trail.
 */
@Component({
  selector: 'app-suspend-company-drawer',
  standalone: true,
  imports: [FormsModule, MatIconModule, UiDrawerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-drawer [(open)]="open" width="440px" [title]="title()">
      <form class="sc" (ngSubmit)="submit()">
        <div class="sc__warn">
          <mat-icon>block</mat-icon>
          <p>Users of {{ names().length === 1 ? names()[0] : names().length + ' companies' }} are signed out and cannot sign in.
            Trackers keep reporting and no data is deleted. You can re-activate at any time.</p>
        </div>

        <fieldset class="sc__presets">
          <legend>Reason</legend>
          @for (p of presets; track p) {
            <label class="sc__opt" [class.sc__opt--on]="choice() === p">
              <input type="radio" name="reason" [value]="p" [ngModel]="choice()" (ngModelChange)="choice.set($event)" />{{ p }}
            </label>
          }
          <label class="sc__opt" [class.sc__opt--on]="choice() === 'other'">
            <input type="radio" name="reason" value="other" [ngModel]="choice()" (ngModelChange)="choice.set($event)" />Other
          </label>
        </fieldset>

        <label class="sc__note">
          <span>{{ choice() === 'other' ? 'Describe the reason' : 'Note (optional)' }}</span>
          <textarea rows="3" name="note" maxlength="400" [ngModel]="note()" (ngModelChange)="note.set($event)"
                    placeholder="e.g. Invoice INV-2026-118 unpaid since 1 Nov"></textarea>
          @if (choice() === 'other' && touched() && reasonText().length < 5) {
            <em>At least 5 characters</em>
          }
        </label>

        <div class="sc__actions">
          <button type="button" class="sc__btn" (click)="open.set(false)">Cancel</button>
          <button type="submit" class="sc__btn sc__btn--danger" [disabled]="busy()">
            {{ busy() ? 'Suspending…' : (names().length > 1 ? 'Suspend ' + names().length + ' companies' : 'Suspend company') }}
          </button>
        </div>
      </form>
    </ui-drawer>
  `,
  styles: [`
    .sc { display: flex; flex-direction: column; gap: 16px; }
    .sc__warn { display: flex; gap: 10px; padding: 12px 14px; border-radius: 10px; background: #fff1f2; color: #9f1239; font-size: .84rem; }
    .sc__warn p { margin: 0; }
    .sc__warn mat-icon { flex: 0 0 auto; }
    .sc__presets { display: flex; flex-direction: column; gap: 6px; margin: 0; padding: 0; border: 0; }
    .sc__presets legend { margin-bottom: 6px; font-size: .8rem; font-weight: 600; color: #334155; }
    .sc__opt { display: flex; align-items: center; gap: 10px; padding: 10px 12px; border: 1px solid #e2e8f0; border-radius: 10px; font-size: .88rem; cursor: pointer; }
    .sc__opt--on { border-color: #0f766e; background: #f0fdfa; }
    .sc__opt input { accent-color: #0f766e; }
    .sc__note { display: flex; flex-direction: column; gap: 6px; font-size: .8rem; font-weight: 600; color: #334155; }
    .sc__note textarea { padding: 10px 12px; border: 1px solid #e2e8f0; border-radius: 8px; font: inherit; font-weight: 400; font-size: .88rem; resize: vertical; }
    .sc__note textarea:focus { outline: 2px solid rgba(15, 118, 110, .22); border-color: #0f766e; }
    .sc__note em { font-style: normal; font-weight: 500; color: #e11d48; }
    .sc__actions { display: flex; justify-content: flex-end; gap: 8px; }
    .sc__btn { height: 40px; padding: 0 16px; border-radius: 8px; border: 1px solid #e2e8f0; background: #fff; font: inherit; font-weight: 600; cursor: pointer; }
    .sc__btn--danger { background: #be123c; border-color: #be123c; color: #fff; }
    .sc__btn:disabled { opacity: .6; cursor: not-allowed; }
  `]
})
export class SuspendCompanyDrawerComponent {
  readonly open = model(false);
  readonly names = input<string[]>([]);
  readonly busy = input(false);
  readonly confirmed = output<string>();

  readonly presets = PRESETS;
  readonly choice = signal<string>(PRESETS[0]);
  readonly note = signal('');
  readonly touched = signal(false);

  constructor() {
    // Fresh form every time the drawer opens.
    effect(() => {
      if (this.open()) {
        this.choice.set(PRESETS[0]);
        this.note.set('');
        this.touched.set(false);
      }
    });
  }

  title(): string {
    return this.names().length > 1 ? `Suspend ${this.names().length} companies` : `Suspend ${this.names()[0] ?? 'company'}`;
  }

  reasonText(): string {
    const note = this.note().trim();
    if (this.choice() === 'other') return note;
    return note ? `${this.choice()} — ${note}` : this.choice();
  }

  submit(): void {
    this.touched.set(true);
    const reason = this.reasonText();
    if (reason.length < 5) return;
    this.confirmed.emit(reason);
  }
}
