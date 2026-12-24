import { Component, OnDestroy, OnInit } from '@angular/core';
import { FormBuilder, FormGroup, Validators } from '@angular/forms';
import { Meta } from '@angular/platform-browser';
import { Router } from '@angular/router';
import { catchError, of, switchMap } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { TENANT_SWITCHED_OFF_MESSAGE } from '../../../core/models/platform.model';
import { authErrorMessage } from '../auth-error-message';
import { takeReturn } from '../../../core/utils/return-after-sign-in.util';

@Component({
  standalone: false,
  selector: 'app-login',
  templateUrl: './login.component.html',
  styleUrls: ['./login.component.scss']
})
export class LoginComponent implements OnInit, OnDestroy {
  form: FormGroup;
  loading = false;
  hidePassword = true;
  /** Off until the user ticks it; on again only for a user who was remembered before. */
  rememberMe = false;
  serverError: string | null = null;
  readonly year = new Date().getFullYear();

  constructor(
    private fb: FormBuilder,
    private auth: AuthService,
    private platform: PlatformService,
    private router: Router,
    private toast: UiToastService,
    private meta: Meta
  ) {
    this.form = this.fb.group({
      email: ['', [Validators.required, Validators.email]],
      password: ['', Validators.required]
    });

    if (this.auth.isLoggedIn()) {
      this.router.navigate([this.auth.getHomeRoute()]);
    }
  }

  ngOnInit(): void {
    this.meta.updateTag({ name: 'robots', content: 'noindex, nofollow' });

    const savedEmail = this.auth.getRememberedEmail();
    if (savedEmail) {
      this.form.patchValue({ email: savedEmail });
      this.rememberMe = true;
    }
  }

  ngOnDestroy(): void {
    this.meta.updateTag({ name: 'robots', content: 'index, follow' });
  }

  submit(): void {
    this.form.markAllAsTouched();
    this.form.updateValueAndValidity({ emitEvent: false });
    if (this.form.invalid) {
      this.toast.warning('Please enter a valid email and password.');
      return;
    }

    // Unticked: forget a previously remembered email now, whatever the outcome. Ticked: the
    // email is stored only once the sign-in has succeeded (see `next` below).
    const rememberEmail = this.rememberMe;
    const email = String(this.form.get('email')?.value || '').trim();
    if (!rememberEmail) {
      this.auth.setRememberedEmail(null);
    }

    this.loading = true;
    this.serverError = null;
    this.auth.login(this.form.value).pipe(
      switchMap(user =>
        this.platform.getMyWorkspace().pipe(
          catchError(() => of(null)),
          switchMap(ws => {
            if (ws?.homeRoute) this.auth.setHomeRoute(ws.homeRoute);
            return this.platform.getMySecuritySummary().pipe(
              catchError(() => of(null)),
              switchMap(security => {
                this.auth.applySecuritySessionPolicy(security);
                return of(user);
              })
            );
          })
        )
      )
    ).subscribe({
      next: () => {
        this.loading = false;
        this.serverError = null;
        if (rememberEmail) {
          this.auth.setRememberedEmail(email);
        }
        const scanned = takeReturn();
        if (scanned) void this.router.navigateByUrl(scanned);
        else this.router.navigate([this.auth.getHomeRoute()]);
      },
      error: err => {
        this.loading = false;
        const code = err?.error?.code || err?.error?.Code || '';
        const data = err?.error?.data;
        let message = authErrorMessage(err, 'Invalid email or password');
        if (code === 'password_change_required' && data?.passwordChangeTicket) {
          this.router.navigate(['/auth/reset-password'], {
            state: { ticket: data.passwordChangeTicket, mustChange: true }
          });
          return;
        }
        if (code === 'tenant_deactivated') {
          message = err?.error?.message || TENANT_SWITCHED_OFF_MESSAGE;
        } else if (code === 'SUBSCRIPTION_SUSPENDED' || code === 'subscription_expired') {
          message = err?.error?.message
            || 'Your company subscription has expired and access is blocked. Contact SheikhGo billing to renew.';
        }
        this.serverError = message;
        this.toast.error(message);
      }
    });
  }

  forgotPassword(): void {
    this.router.navigate(['/auth/forgot-password']);
  }

  socialLogin(provider: 'google' | 'microsoft'): void {
    this.toast.info(`${provider[0].toUpperCase()}${provider.slice(1)} login is not configured yet.`);
  }
}
