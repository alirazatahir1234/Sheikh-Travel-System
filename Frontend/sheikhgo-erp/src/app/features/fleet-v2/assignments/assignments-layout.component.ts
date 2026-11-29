import { ChangeDetectionStrategy, Component, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { FleetApi } from '../core/fleet-api.service';
import { TYPE_LABEL, downloadBlob, fmtDate } from '../core/format';
import { TenantService } from '../core/tenant.service';
import { SectionHeaderComponent, SectionTab } from '../shared/ui';
import { BulkAssignDialogComponent } from './bulk-assign-dialog.component';

@Component({
  selector: 'sg-assignments-layout',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, RouterLink, SectionHeaderComponent, BulkAssignDialogComponent],
  template: `
    <sg-section-header crumb="Fleet / Assignments" title="Assignments" [tabs]="tabs()">
      <button type="button" class="btn" (click)="bulk.set(true)" [disabled]="tenant.isAllCompanies()">Bulk assign</button>
      <button type="button" class="btn" (click)="export()">Export</button>
      <a class="btn primary" routerLink="/fleet-v2/assignments/new" [class.dis]="tenant.isAllCompanies()">+ New assignment</a>
    </sg-section-header>
    <router-outlet />
    @if (bulk()) { <sg-bulk-assign-dialog (closed)="bulk.set(false)" (done)="tenant.version.update(bump)" /> }
  `,
  styles: ['.dis{opacity:.5;pointer-events:none}'],
})
export class AssignmentsLayoutComponent {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  bulk = signal(false);
  bump = (v: number) => v + 1;
  tabs = signal<SectionTab[]>(this.make(0));

  constructor() {
    effect(() => { this.tenant.version(); untracked(() => this.api.assignments('approvals').subscribe((a) => this.tabs.set(this.make(a.length)))); });
  }

  private make(approvals: number): SectionTab[] {
    return [
      { label: 'Timeline', link: '/fleet-v2/assignments', exact: true },
      { label: 'List', link: '/fleet-v2/assignments/list' },
      { label: 'Approvals', link: '/fleet-v2/assignments/approvals', badge: approvals || null },
      { label: 'Handovers & returns', link: '/fleet-v2/assignments/handovers' },
      { label: 'History', link: '/fleet-v2/assignments/history' },
    ];
  }

  export(): void {
    this.api.assignments('list').subscribe((open) => this.api.assignments('history').subscribe((hist) => {
      const head = 'Number,Vehicle,Driver,Type,Status,Start,Expected return,Returned';
      const cell = (v: unknown) => { const s = v == null ? '' : String(v); return /[",\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s; };
      const lines = [...open, ...hist].map((a) => [a.number, a.vehiclePlate, a.driverName, TYPE_LABEL[a.type], a.isOverdue ? 'Overdue' : a.status,
        fmtDate(a.startUtc, 'd MMM, h:mm a'), a.expectedReturnUtc ? fmtDate(a.expectedReturnUtc, 'd MMM, h:mm a') : '', a.returnedUtc ? fmtDate(a.returnedUtc, 'd MMM, h:mm a') : ''].map(cell).join(','));
      downloadBlob(new Blob(['﻿' + [head, ...lines].join('\r\n')], { type: 'text/csv;charset=utf-8' }), `assignments-${new Date().toISOString().slice(0, 10)}.csv`);
    }));
  }
}
