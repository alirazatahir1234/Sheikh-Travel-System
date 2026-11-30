import { Component, HostListener, OnInit, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { ImpersonationUser } from '../../../core/models/platform.model';
import { apiErrorMessage } from '../../../core/utils/api-error.util';

const MIN_REASON = 10;

/** Pick a user of the company, say why, and start a read-only view of their account. */
@Component({
  selector: 'sg-act-as-dialog',
  standalone: true,
  imports: [FormsModule],
  template: `
    <div class="backdrop" (mousedown)="onBackdrop($event)">
      <div class="dialog" role="dialog" aria-modal="true" aria-label="Act as a user">
        <h2>Act as a user of {{ companyName() }}</h2>
        <p class="note">
          Read-only for 30 minutes, in this tab only. Nothing can be changed. The start and end are
          written to the company's audit log with your name and reason.
        </p>

        <label for="act-as-user">User</label>
        <select id="act-as-user" [(ngModel)]="userId">
          <option [ngValue]="null" disabled>{{ loading() ? 'Loading users…' : 'Choose a user' }}</option>
          @for (user of users(); track user.userId) {
            <option [ngValue]="user.userId">{{ user.fullName }} · {{ user.role }} · {{ user.email }}</option>
          }
        </select>
        @if (!loading() && !users().length && !error()) {
          <p class="note">This company has no user who can be viewed this way.</p>
        }

        <label for="act-as-reason">Reason</label>
        <textarea id="act-as-reason" rows="3" maxlength="300" [(ngModel)]="reason"
                  placeholder="For example: customer says today's trips are missing"></textarea>

        @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

        <div class="foot">
          <button type="button" (click)="closed.emit()" [disabled]="busy()">Cancel</button>
          <button type="button" class="primary" (click)="start()" [disabled]="!canStart">
            {{ busy() ? 'Starting…' : 'Start read-only view' }}
          </button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .backdrop { position: fixed; inset: 0; z-index: 1200; display: flex; align-items: center;
      justify-content: center; padding: 16px; background: rgba(15, 23, 42, .5); }
    .dialog { width: 100%; max-width: 480px; max-height: 100%; overflow: auto; background: #fff;
      color: #0f172a; border-radius: 12px; padding: 20px; display: flex; flex-direction: column; gap: 8px; }
    h2 { margin: 0; font-size: 18px; }
    label { font-size: 13px; font-weight: 600; margin-top: 8px; }
    select, textarea { width: 100%; box-sizing: border-box; border: 1px solid #cbd5e1; border-radius: 8px;
      padding: 8px 10px; font: inherit; }
    .note { margin: 0; font-size: 13px; color: #475569; }
    .error { margin: 0; font-size: 13px; color: #b91c1c; }
    .foot { display: flex; justify-content: flex-end; gap: 8px; margin-top: 8px; }
    button { border: 1px solid #cbd5e1; border-radius: 8px; background: #fff; padding: 8px 14px; cursor: pointer; }
    button.primary { background: #0f766e; border-color: #0f766e; color: #fff; }
    button:disabled { opacity: .55; cursor: default; }
  `]
})
export class ActAsDialogComponent implements OnInit {
  private readonly platform = inject(PlatformService);
  private readonly auth = inject(AuthService);

  readonly tenantId = input.required<number>();
  readonly companyName = input.required<string>();
  readonly closed = output<void>();

  readonly users = signal<ImpersonationUser[]>([]);
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);

  userId: number | null = null;
  reason = '';

  get canStart(): boolean {
    return !this.busy() && this.userId != null && this.reason.trim().length >= MIN_REASON;
  }

  ngOnInit(): void {
    this.platform.getImpersonationUsers(this.tenantId()).subscribe({
      next: users => {
        this.users.set(users);
        this.loading.set(false);
      },
      error: err => {
        this.loading.set(false);
        this.error.set(apiErrorMessage(err, 'The users could not be loaded.'));
      }
    });
  }

  start(): void {
    if (!this.canStart) return;
    this.busy.set(true);
    this.error.set(null);
    const tenantId = this.tenantId();
    this.platform.startImpersonation(tenantId, this.userId!, this.reason.trim()).subscribe({
      next: started => this.auth.startActing({
        token: started.token,
        expiresAtUtc: started.expiresAtUtc,
        tenantName: started.tenantName,
        returnUrl: `/platform/tenants/${tenantId}`,
        user: {
          accessToken: '',
          refreshToken: '',
          fullName: started.user.fullName,
          roles: started.user.roles,
          permissions: started.user.permissions,
          userId: started.user.userId,
          tenantId: started.user.tenantId,
          email: started.user.email
        }
      }),
      error: err => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(err, 'The session could not be started.'));
      }
    });
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (!this.busy()) this.closed.emit();
  }

  onBackdrop(event: MouseEvent): void {
    if (event.target === event.currentTarget && !this.busy()) this.closed.emit();
  }
}
