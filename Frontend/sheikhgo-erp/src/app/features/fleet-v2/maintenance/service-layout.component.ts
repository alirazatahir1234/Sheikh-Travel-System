import { ChangeDetectionStrategy, Component, effect, inject, untracked } from '@angular/core';
import { Router, RouterOutlet } from '@angular/router';
import { TenantService } from '../core/tenant.service';
import { SectionHeaderComponent, SectionTab } from '../shared/ui';
import { MaintenanceApi } from './maintenance-api.service';
import { NewWorkOrderDialogComponent, ReportIssueDialogComponent, ServiceUi } from './service-ui';

/** /fleet-v2/service — header, tabs and the two shared dialogs of the redesigned maintenance module. */
@Component({
  selector: 'sg-service-layout',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [ServiceUi],
  imports: [RouterOutlet, SectionHeaderComponent, NewWorkOrderDialogComponent, ReportIssueDialogComponent],
  template: `
    <sg-section-header crumb="Fleet / Service" title="Maintenance" [tabs]="tabs">
      @if (api.can('request')) {
        <button type="button" class="btn" (click)="ui.reportIssue.set({})" [disabled]="tenant.readOnly()">Report issue</button>
      }
      @if (api.can('workOrder')) {
        <button type="button" class="btn primary" (click)="ui.newWorkOrder.set({})" [disabled]="tenant.readOnly()">+ Work order</button>
      }
    </sg-section-header>
    <router-outlet />

    @if (ui.newWorkOrder(); as p) {
      <sg-new-work-order-dialog [prefill]="p" (closed)="ui.newWorkOrder.set(null)" (created)="woCreated($event)" />
    }
    @if (ui.reportIssue(); as r) {
      <sg-report-issue-dialog [vehicle]="r.vehicleId" (closed)="ui.reportIssue.set(null)" (created)="issueCreated()" />
    }
  `,
})
export class ServiceLayoutComponent {
  readonly api = inject(MaintenanceApi);
  readonly ui = inject(ServiceUi);
  readonly tenant = inject(TenantService);
  private router = inject(Router);

  readonly tabs: SectionTab[] = [
    { label: 'Overview', link: '/fleet-v2/service', exact: true },
    { label: 'Issues & requests', link: '/fleet-v2/service/issues' },
    { label: 'Work orders', link: '/fleet-v2/service/work-orders' },
    { label: 'Schedules & programs', link: '/fleet-v2/service/programs' },
    { label: 'AI predictions', link: '/fleet-v2/service/predictions' },
    { label: 'Parts & vendors', link: '/fleet/maintenance/parts' },
    { label: 'Reports', link: '/fleet/maintenance/reports' },
  ];

  constructor() {
    // company switch → cached vehicles / workshops belong to the old tenant
    effect(() => { this.tenant.version(); untracked(() => this.api.resetCaches()); });
  }

  woCreated(id: number): void {
    this.ui.newWorkOrder.set(null);
    this.ui.changed();
    void this.router.navigate(['/fleet-v2/service/work-orders', id]);
  }

  issueCreated(): void {
    this.ui.reportIssue.set(null);
    this.ui.changed();
  }
}
