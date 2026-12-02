import { Component, Directive, inject, input } from '@angular/core';
import { AbstractControl, FormGroup, NgControl } from '@angular/forms';
import { WebsiteI18nService } from '../../core/website-i18n.service';

/** An inline error shows once its field is touched: on blur, or after a submit marks every field touched. */
function showsError(control: AbstractControl | null | undefined): boolean {
  return !!control && control.invalid && control.touched;
}

/** Message under one form field, linked from the field by `appFieldErrorId`. */
@Component({
  selector: 'app-field-error',
  standalone: true,
  template: `
    @if (message(); as text) {
      <p class="field-error" [id]="errorId()">{{ text }}</p>
    }
  `,
})
export class FieldErrorComponent {
  readonly control = input.required<AbstractControl>();
  readonly errorId = input.required<string>();
  /** Message key for a failed required check; a confirmation checkbox says "tick this box" instead. */
  readonly requiredKey = input('form.error.required');

  private readonly i18n = inject(WebsiteI18nService);

  message(): string | null {
    const control = this.control();
    if (!showsError(control)) return null;
    const errors = control.errors ?? {};
    if (errors['required']) return this.i18n.t(this.requiredKey());
    if (errors['email']) return this.i18n.t('form.error.email');
    if (errors['minlength']) {
      return this.i18n.t('form.error.minLength').replace('{min}', String(errors['minlength'].requiredLength));
    }
    return this.i18n.t('form.error.invalid');
  }
}

/** Marks a form field aria-invalid and points it at its error message while that message shows. */
@Directive({
  selector: '[appFieldErrorId]',
  standalone: true,
  host: {
    '[attr.aria-invalid]': 'invalid() ? "true" : null',
    '[attr.aria-describedby]': 'invalid() ? appFieldErrorId() : null',
  },
})
export class FieldErrorIdDirective {
  readonly appFieldErrorId = input.required<string>();

  private readonly ngControl = inject(NgControl, { self: true });

  invalid(): boolean {
    return showsError(this.ngControl.control);
  }
}

/** After a failed submit, moves focus to the first invalid field (controls are declared in page order). */
export function focusFirstInvalidField(form: FormGroup, host: HTMLElement): void {
  const name = Object.keys(form.controls).find(key => form.controls[key].invalid);
  if (name) host.querySelector<HTMLElement>(`[formcontrolname="${name}"]`)?.focus();
}
