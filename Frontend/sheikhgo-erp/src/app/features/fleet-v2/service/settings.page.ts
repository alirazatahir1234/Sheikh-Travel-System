import { ChangeDetectionStrategy, Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { ServiceApi } from './service-api.service';
import { MaintenanceSettings } from './service.models';

/** Approval limit, monthly budget and auto-drafted work orders, per company. */
@Component({
  selector: 'sg-service-settings',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule],
  template: `
    <main class="page-body">
      @if (error()) { <div class="banner bad" role="alert">{{ error() }}</div> }
      @if (s(); as cur) {
        <section class="card card-pad set">
          <h2>Approvals & budget</h2>
          <p class="muted small">Every work order estimate needs an approval. Above the limit, a second, different person must approve as well. Amounts are in {{ cur.currencyCode || 'your company currency' }}.</p>
          <label class="field">Second approval above<input type="number" min="0" [(ngModel)]="limit" [disabled]="!canManage" placeholder="No limit: one approval is enough" /></label>
          <label class="field">Monthly maintenance budget<input type="number" min="0" [(ngModel)]="budget" [disabled]="!canManage" placeholder="Not set" /></label>
          <label class="check"><input type="checkbox" [(ngModel)]="autoDraft" [disabled]="!canManage" /> Draft a work order when a program task becomes due soon (it still needs approval)</label>
          @if (canManage) { <button type="button" class="btn primary" [disabled]="busy()" (click)="save()">Save</button> }
        </section>
      }
    </main>`,
  styles: ['.set{max-width:640px;display:flex;flex-direction:column;gap:10px}.set h2{margin:0}.small{font-size:12px}.check{display:flex;gap:8px;align-items:center;font-size:13px;min-height:36px}'],
})
export class ServiceSettingsPage {
  private readonly api = inject(ServiceApi);
  private readonly toast = inject(ToastService);
  private readonly auth = inject(AuthService);
  private readonly tenant = inject(TenantService);
  readonly canManage = this.auth.hasPermission('Maintenance.Manage');
  readonly s = signal<MaintenanceSettings | null>(null);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  limit: number | null = null; budget: number | null = null; autoDraft = false;

  constructor() { effect(() => { this.tenant.version(); untracked(() => this.load()); }); }

  load(): void {
    this.api.settings().subscribe({ next: (s) => this.apply(s), error: (e) => this.error.set(apiErrorMessage(e)) });
  }
  private apply(s: MaintenanceSettings): void { this.s.set(s); this.limit = s.approvalLimit; this.budget = s.monthlyBudget; this.autoDraft = s.autoDraftWorkOrders; }
  save(): void {
    this.busy.set(true);
    this.api.saveSettings({ approvalLimit: Number(this.limit) > 0 ? Number(this.limit) : null, monthlyBudget: Number(this.budget) > 0 ? Number(this.budget) : null, autoDraftWorkOrders: this.autoDraft })
      .subscribe({ next: (s) => { this.busy.set(false); this.apply(s); this.toast.show('Settings saved'); }, error: (e) => { this.busy.set(false); this.toast.error(apiErrorMessage(e)); } });
  }
}
