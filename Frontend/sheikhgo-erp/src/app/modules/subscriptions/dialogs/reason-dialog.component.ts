import { Component, OnInit, computed, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ConsequencePreview } from '../../../core/subscription/subscription.models';
import { ActionDialogComponent } from '../shared/action-dialog.component';

export interface ReasonDialogField {
  key: string;
  label: string;
  type: 'text' | 'password' | 'number' | 'date' | 'select' | 'checkbox' | 'radio';
  required?: boolean;
  value?: string | number | boolean | null;
  options?: { value: string; label: string }[];
  min?: string | number;
  max?: string | number;
  minLength?: number;
  help?: string;
  placeholder?: string;
  showWhen?: { key: string; value: string | number | boolean };
}

export interface ReasonDialogConfig {
  title: string;
  context?: string | null;
  status?: string | null;
  confirmLabel: string;
  danger?: boolean;
  reasonLabel?: string;
  reasonRequired?: boolean;
  reasonPlaceholder?: string;
  /** No reason box at all (implies not required), for an action whose record needs no free text. */
  hideReason?: boolean;
  fields?: ReasonDialogField[];
  /** Fixed "What happens" lines for actions the API has no preview route for. */
  consequences?: string[];
}

export interface ReasonDialogResult {
  reason: string;
  values: Record<string, string | number | boolean | null>;
}

/**
 * A small write that needs a reason and at most a few fields (void an invoice, issue a credit
 * note, approve an override, change a device licence). Same frame as every other S8 dialog; the
 * page that opens it makes the call and feeds back `busy` and `error`.
 */
@Component({
  selector: 'sgs-reason-dialog',
  standalone: true,
  imports: [FormsModule, ActionDialogComponent],
  template: `
    <sgs-action-dialog
      [title]="config().title"
      [context]="config().context ?? null"
      [status]="config().status ?? null"
      [confirmLabel]="config().confirmLabel"
      [confirmDisabled]="invalid()"
      [danger]="config().danger ?? false"
      [busy]="busy()"
      [error]="error() ?? localError()"
      [showPreview]="!!preview()"
      [preview]="preview()"
      (closed)="closed.emit()"
      (confirmed)="confirm()">

      @for (field of fields(); track field.key) {
        @if (isFieldVisible(field)) {
          @switch (field.type) {
            @case ('checkbox') {
              <label class="sgs-check">
                <input type="checkbox" [(ngModel)]="values[field.key]" (ngModelChange)="touch()" /> {{ field.label }}
              </label>
            }
            @case ('radio') {
              <div class="sgs-field">
                <span class="label">{{ field.label }}</span>
                @for (option of field.options ?? []; track option.value) {
                  <label class="sgs-check">
                    <input type="radio" [name]="'sgs-r-' + field.key" [value]="option.value" [(ngModel)]="values[field.key]" (ngModelChange)="touch()" />
                    {{ option.label }}
                  </label>
                }
              </div>
            }
            @case ('select') {
              <div class="sgs-field">
                <label [for]="'sgs-f-' + field.key">{{ field.label }}{{ field.required ? ' *' : '' }}</label>
                <select [id]="'sgs-f-' + field.key" class="sgs-select" [(ngModel)]="values[field.key]" (ngModelChange)="touch()">
                  @if (field.placeholder) { <option value="" disabled>{{ field.placeholder }}</option> }
                  @for (option of field.options ?? []; track option.value) { <option [value]="option.value">{{ option.label }}</option> }
                </select>
                @if (field.help) { <span class="help">{{ field.help }}</span> }
              </div>
            }
            @default {
              <div class="sgs-field">
                <label [for]="'sgs-f-' + field.key">{{ field.label }}{{ field.required ? ' *' : '' }}</label>
                <input [id]="'sgs-f-' + field.key" class="sgs-input" [type]="field.type" [min]="field.min ?? null" [max]="field.max ?? null"
                       [attr.step]="field.type === 'number' ? 'any' : null" [placeholder]="field.placeholder ?? ''"
                       [attr.autocomplete]="field.type === 'password' ? 'new-password' : 'off'"
                       [(ngModel)]="values[field.key]" (ngModelChange)="touch()" />
                @if (field.help) { <span class="help">{{ field.help }}</span> }
              </div>
            }
          }
        }
      }

      @if (!config().hideReason) {
        <div class="sgs-field">
          <label for="sgs-reason-text">{{ config().reasonLabel ?? 'Reason' }}{{ reasonRequired() ? ' *' : '' }}</label>
          <textarea id="sgs-reason-text" class="sgs-textarea" rows="2" maxlength="480" [(ngModel)]="reason" (ngModelChange)="touch()"
                    [placeholder]="config().reasonPlaceholder ?? 'Stored with your name on the Activity tab and in Audit Center'"></textarea>
        </div>
      }
    </sgs-action-dialog>
  `
})
export class ReasonDialogComponent implements OnInit {
  readonly config = input.required<ReasonDialogConfig>();
  readonly busy = input(false);
  readonly error = input<string | null>(null);

  readonly closed = output<void>();
  readonly confirmed = output<ReasonDialogResult>();

  reason = '';
  values: Record<string, string | number | boolean | null> = {};

  readonly localError = signal<string | null>(null);
  private readonly revision = signal(0);

  readonly fields = computed(() => this.config().fields ?? []);
  readonly reasonRequired = computed(() => !this.config().hideReason && (this.config().reasonRequired ?? true));
  readonly invalid = computed(() => {
    this.revision();
    return this.problem() !== null;
  });
  readonly preview = computed<ConsequencePreview | null>(() => {
    const lines = this.config().consequences ?? [];
    return lines.length
      ? { title: 'What happens', lines: [], notes: lines }
      : null;
  });

  ngOnInit(): void {
    for (const field of this.fields()) {
      this.values[field.key] = field.value ?? (field.type === 'checkbox' ? false : field.type === 'number' ? null : '');
    }
    this.touch();
  }

  touch(): void {
    this.revision.update(v => v + 1);
    this.localError.set(null);
  }

  confirm(): void {
    const problem = this.problem();
    if (problem) {
      this.localError.set(problem);
      return;
    }
    this.confirmed.emit({ reason: this.reason.trim(), values: { ...this.values } });
  }

  isFieldVisible(field: ReasonDialogField): boolean {
    if (!field.showWhen) return true;
    return this.values[field.showWhen.key] === field.showWhen.value;
  }

  private problem(): string | null {
    for (const field of this.fields()) {
      if (!this.isFieldVisible(field)) continue;
      const value = this.values[field.key];
      if (field.required) {
        if (value === null || value === undefined || value === '' || (typeof value === 'string' && !value.trim())) {
          return `${field.label} is required.`;
        }
        if (field.type === 'number' && !(Number(value) > 0)) return `${field.label} must be more than zero.`;
      }
      if (field.minLength && typeof value === 'string' && value.length > 0 && value.length < field.minLength) {
        return `${field.label} must be at least ${field.minLength} characters.`;
      }
    }
    if (this.reasonRequired() && !this.reason.trim()) return 'A reason is required.';
    return null;
  }
}
