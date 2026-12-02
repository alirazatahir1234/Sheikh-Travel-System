import { Component, OnDestroy, inject, signal } from '@angular/core';
import { AuthService } from '../../../core/services/auth.service';

/** The red bar shown on every screen of a support session. */
@Component({
  selector: 'sg-acting-bar',
  standalone: true,
  template: `
    @if (session; as s) {
      <div class="bar" role="status">
        <span class="who">Acting as <strong>{{ s.user.fullName }}</strong> · {{ s.tenantName }}</span>
        <span class="meta">Read-only · {{ remaining() }} left</span>
        <button type="button" (click)="exit()">Exit</button>
      </div>
    }
  `,
  styles: [`
    :host { display: block; position: sticky; top: 0; z-index: 1100; }
    .bar { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 16px; padding: 8px 16px;
      background: #b91c1c; color: #fff; font-size: 13px; }
    .who { flex: 1 1 auto; }
    .meta { font-variant-numeric: tabular-nums; }
    button { border: 1px solid #fff; border-radius: 6px; background: #fff; color: #b91c1c;
      font-weight: 600; padding: 4px 14px; cursor: pointer; }
  `]
})
export class ActingBarComponent implements OnDestroy {
  private readonly auth = inject(AuthService);
  readonly session = this.auth.acting;
  readonly remaining = signal('');
  private timer: ReturnType<typeof setInterval> | null = null;

  constructor() {
    if (!this.session) return;
    this.tick();
    this.timer = setInterval(() => this.tick(), 1000);
  }

  ngOnDestroy(): void {
    this.stopTimer();
  }

  exit(): void {
    this.auth.endActing();
  }

  private tick(): void {
    const seconds = Math.max(0, Math.floor((Date.parse(this.session!.expiresAtUtc) - Date.now()) / 1000));
    this.remaining.set(`${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`);
    if (seconds === 0) {
      this.stopTimer();
      this.auth.endActing();
    }
  }

  private stopTimer(): void {
    if (this.timer) clearInterval(this.timer);
    this.timer = null;
  }
}
