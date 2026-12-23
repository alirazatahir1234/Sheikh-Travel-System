import { routeData } from '../core/route-signals';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { Subject, debounceTime, filter } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { TYPE_LABEL, fmtDate } from '../core/format';
import { AssignmentBrief } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { IconComponent } from '../shared/icon.component';

const COPY: Record<string, { title: string; empty: string }> = {
  list: { title: 'Open assignments', empty: 'No open assignments.' },
  approvals: { title: 'Waiting for approval', empty: 'Nothing waiting for approval. Drafts saved from “New assignment” appear here.' },
  handovers: { title: 'Due out or due back in the next 48 hours', empty: 'No handovers or returns in the next 48 hours.' },
  history: { title: 'Closed assignments', empty: 'No history yet.' },
};

@Component({
  selector: 'sg-assignment-list-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, RouterOutlet, IconComponent],
  template: `
    <main class="page-body">
      <section class="card clip">
        <div class="bar"><h2 class="spacer">{{ copy().title }} <span class="muted">· {{ rows().length }}</span></h2>
          <label class="search s260"><sg-icon name="search" [size]="15" /><input aria-label="Search assignments" placeholder="Number, plate or driver" (input)="q$.next($any($event.target).value)" /></label>
        </div>
        <div class="tbl-wrap"><table class="tbl" style="min-width:860px">
          <thead><tr><th>Assignment</th><th>Vehicle</th><th>Driver</th><th>Type</th><th>{{ tab() === 'handovers' ? 'Due' : 'Period' }}</th><th>Status</th><th></th></tr></thead>
          <tbody>
            @for (a of rows(); track a.id) {
              <tr>
                <td><a class="strong" [routerLink]="['/fleet/assignments', a.id]">{{ a.number }}</a></td>
                <td><a class="plain" [routerLink]="['/vehicles', a.vehicleId]">{{ a.vehiclePlate }}</a></td>
                <td>@if (a.driverId) { <a class="plain" [routerLink]="['/drivers', a.driverId]">{{ a.driverName }}</a> } @else { <span class="sub">Not set</span> }</td>
                <td>{{ type(a) }}</td>
                <td>{{ tab() === 'handovers' ? due(a) : period(a) }}</td>
                <td><span class="pill sq" [class.bad]="a.isOverdue" [class.teal]="!a.isOverdue && a.status === 'Active'" [class.warn]="a.status === 'Draft' || a.status === 'Scheduled'"
                          [class.neutral]="a.status === 'Completed' || a.status === 'Cancelled'">{{ a.isOverdue ? 'Overdue' : a.status === 'Scheduled' ? 'Upcoming' : a.status === 'Draft' ? 'Awaiting approval' : a.status }}</span></td>
                <td style="text-align:right">
                  @if (tab() === 'approvals') { <button type="button" class="btn sm primary" (click)="approve(a)" [disabled]="tenant.isAllCompanies()">Approve</button> }
                  @else { <a class="btn sm" [routerLink]="['/fleet/assignments', a.id]">Open</a> }
                </td>
              </tr>
            } @empty { <tr><td colspan="7" class="empty">{{ loaded() ? copy().empty : 'Loading…' }}</td></tr> }
          </tbody>
        </table></div>
      </section>
    </main>
    <router-outlet />`,
  styles: ['.clip{overflow:hidden}.bar{display:flex;flex-wrap:wrap;gap:10px;align-items:center;padding:12px 14px;border-bottom:1px solid var(--sg-line)}.s260{width:260px;height:36px}.strong{font-weight:700;text-decoration:none}.plain{color:var(--sg-ink);text-decoration:none;font-weight:600}@media (max-width:640px){.bar{padding:10px 12px;gap:8px}.s260{width:100%;height:42px;font-size:15px}.bar>.select{flex:1 1 140px;height:42px}}'],
})
export class AssignmentListPage {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  private toast = inject(ToastService);
  private router = inject(Router);
  private destroy = inject(DestroyRef);

  /** from route data */
  tab = routeData<'list' | 'approvals' | 'handovers' | 'history'>('tab', 'list');
  rows = signal<AssignmentBrief[]>([]);
  loaded = signal(false);
  q = signal(''); q$ = new Subject<string>();
  copy = computed(() => COPY[this.tab()]);

  type = (a: AssignmentBrief) => TYPE_LABEL[a.type];
  period(a: AssignmentBrief): string {
    const end = a.returnedUtc ?? a.expectedReturnUtc;
    return end ? `${fmtDate(a.startUtc, 'd MMM').replace(/^0/, '')} – ${fmtDate(end)}` : `${fmtDate(a.startUtc)} – open`;
  }
  due(a: AssignmentBrief): string {
    if (a.status === 'Scheduled') return `Out ${fmtDate(a.startUtc, 'd MMM, h:mm a')}`;
    return a.expectedReturnUtc ? `Back ${fmtDate(a.expectedReturnUtc, 'd MMM, h:mm a')}` : '—';
  }

  constructor() {
    this.q$.pipe(debounceTime(250), takeUntilDestroyed(this.destroy)).subscribe((v) => this.q.set(v));
    effect(() => { const t = this.tab(); const q = this.q(); this.tenant.version(); untracked(() => this.load(t, q)); });
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd), takeUntilDestroyed(this.destroy)).subscribe(() => this.load(this.tab(), this.q()));
  }

  private load(tab: string, q: string): void {
    this.api.assignments(tab, q || undefined).subscribe((r) => { this.rows.set(r); this.loaded.set(true); });
  }

  approve(a: AssignmentBrief): void {
    this.api.approve(a.id).subscribe(() => { this.toast.show(`${a.number} approved`); this.tenant.version.update((v) => v + 1); });
  }
}
