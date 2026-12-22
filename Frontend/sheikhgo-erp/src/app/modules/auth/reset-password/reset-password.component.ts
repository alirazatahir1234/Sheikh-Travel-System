import { Component, OnInit } from '@angular/core';
import { FormBuilder, FormGroup, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { authErrorMessage } from '../auth-error-message';
import { PASSWORD_MIN_LENGTH_FLOOR, PASSWORD_POLICY_HINTS } from '../../../core/auth/password-policy';

@Component({
  standalone: false,
  selector: 'app-reset-password',
  templateUrl: './reset-password.component.html',
  styleUrls: ['./reset-password.component.scss']
})
export class ResetPasswordComponent implements OnInit {
  form: FormGroup;
  loading = false;
  hidePassword = true;
  token = '';
  mustChange = false;
  /** The API's password rule in words, shown before the user submits. */
  readonly policyHints = PASSWORD_POLICY_HINTS;
  readonly year = new Date().getFullYear();

  constructor(
    private fb: FormBuilder,
    private route: ActivatedRoute,
    private router: Router,
    private auth: AuthService,
    private toast: UiToastService
  ) {
    this.form = this.fb.group({
      password: ['', [Validators.required, Validators.minLength(PASSWORD_MIN_LENGTH_FLOOR)]],
      confirm: ['', Validators.required]
    });
    const nav = this.router.getCurrentNavigation();
    const state = nav?.extras?.state as { ticket?: string; mustChange?: boolean } | undefined;
    if (state?.ticket) {
      this.token = state.ticket;
      this.mustChange = !!state.mustChange;
    }
  }

  ngOnInit(): void {
    if (!this.token) {
      this.token = this.route.snapshot.queryParamMap.get('token') || '';
    }
    if (!this.token) {
      this.toast.error('This reset link is missing a token.');
    }
  }

  get heading(): string {
    return this.mustChange ? 'Set a new password to finish signing in' : 'Reset your password';
  }

  submit(): void {
    this.form.markAllAsTouched();
    if (!this.token) {
      this.toast.error('This reset link is invalid.');
      return;
    }
    if (this.form.invalid) {
      this.toast.warning(`Enter a password of at least ${PASSWORD_MIN_LENGTH_FLOOR} characters.`);
      return;
    }
    const password = this.form.value.password as string;
    const confirm = this.form.value.confirm as string;
    if (password !== confirm) {
      this.toast.warning('Passwords do not match.');
      return;
    }

    this.loading = true;
    this.auth.resetPassword(this.token, password).subscribe({
      next: res => {
        this.loading = false;
        if (res?.success === false) {
          this.toast.error(res.message || 'Could not reset password.');
          return;
        }
        this.toast.success(res?.message || 'Password updated.');
        this.router.navigate(['/auth/login']);
      },
      error: err => {
        this.loading = false;
        this.toast.error(authErrorMessage(err, 'Could not reset password.'));
      }
    });
  }

  backToLogin(): void {
    this.router.navigate(['/auth/login']);
  }
}
