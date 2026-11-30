import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { fromLocalInput, toLocalInput } from '../core/format';
import { AssignmentType, BulkAssignResult, DriverCandidate, VehicleCandidate } from '../core/models';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from '../shared/ui';

/** Register bulk bar "Assign driver" and Assignments "Bulk assign": pair each vehicle with a driver, one transaction per pair. */
@Component({
  selector: 'sg-bulk-assign-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DialogComponent, FormsModule],
  template: `
    <sg-dialog title="Bulk assign" width="min(760px, calc(100vw - 32px))" (closed)="closed.emit()">
      <div class="top">
        <label class="field">Type
          <select [(ngModel)]="type"><option value="Permanent">Permanent</option><option value="Temporary">Temporary</option><option value="Trip">Trip</option></select>
        </label>
        <label class="field">Start<input type="datetime-local" [(ngModel)]="start" /></label>
        @if (type !== 'Permanent') { <label class="field">Expected return<input type="datetime-local" [(ngModel)]="end" /></label> }
        <label class="check" style="align-self:end;padding-bottom:10px"><input type="checkbox" [(ngModel)]="notify" />Notify on WhatsApp</label>
      </div>
      <table class="tbl">
        <thead><tr><th>Vehicle</th><th>Driver</th><th>Result</th></tr></thead>
        <tbody>
          @for (v of rows(); track v.id) {
            <tr>
              <td><b>{{ v.plate }}</b><div class="sub">{{ v.model }}</div></td>
              <td>
                <select class="select" style="width:100%" [ngModel]="pick()[v.id] ?? null" (ngModelChange)="setPick(v.id, $event)" [disabled]="!v.assignable" [attr.aria-label]="'Driver for ' + v.plate">
                  <option [ngValue]="null">{{ v.assignable ? '— choose —' : 'Not assignable (draft)' }}</option>
                  @for (d of drivers(); track d.id) { <option [ngValue]="d.id" [disabled]="!d.selectable || taken(d.id, v.id)">{{ d.name }} · {{ d.tag }}</option> }
                </select>
              </td>
              <td>
                @if (resultFor(v.id); as r) {
                  @if (r.created) { <span class="pill sq ok">{{ r.number }}</span> } @else { <span class="pill sq bad" [title]="r.error ?? ''">{{ r.error }}</span> }
                } @else { <span class="sub">—</span> }
              </td>
            </tr>
          } @empty { <tr><td colspan="3" class="empty">Loading…</td></tr> }
        </tbody>
      </table>
      <p class="muted" style="margin:0;font-size:12px">Each pair runs the same readiness checks as a single assignment. Blocked pairs are skipped; the rest are created.</p>
      <ng-container foot>
        <button type="button" class="btn" (click)="closed.emit()">{{ result() ? 'Close' : 'Cancel' }}</button>
        @if (!result()) { <button type="button" class="btn primary" [disabled]="!pairs().length || busy()" (click)="run()">{{ busy() ? 'Assigning…' : 'Assign ' + pairs().length }}</button> }
      </ng-container>
    </sg-dialog>`,
  styles: ['.top{display:grid;grid-template-columns:repeat(auto-fit,minmax(160px,1fr));gap:10px}'],
})
export class BulkAssignDialogComponent implements OnInit {
  private api = inject(FleetApi);
  private toast = inject(ToastService);
  vehicleIds = input<number[]>([]);
  closed = output<void>();
  done = output<void>();

  rows = signal<VehicleCandidate[]>([]);
  drivers = signal<DriverCandidate[]>([]);
  pick = signal<Record<number, number | null>>({});
  result = signal<BulkAssignResult | null>(null);
  busy = signal(false);
  type: AssignmentType = 'Permanent';
  start = toLocalInput(new Date().toISOString());
  end = toLocalInput(new Date(Date.now() + 3 * 86400000).toISOString());
  notify = true;

  pairs = computed(() => Object.entries(this.pick()).filter(([, d]) => d != null).map(([v, d]) => ({ vehicleId: Number(v), driverId: d as number })));

  ngOnInit(): void {
    forkJoin([this.api.vehicleCandidates(), this.api.driverCandidates(this.vehicleIds()[0] ?? 0, new Date().toISOString(), null)]).subscribe(([v, d]) => {
      const ids = this.vehicleIds();
      this.rows.set(ids.length ? v.filter((x) => ids.includes(x.id)) : v.filter((x) => x.assignable && x.note.includes('no active')));
      this.drivers.set(d);
    });
  }

  setPick(vehicleId: number, driverId: number | null): void { this.pick.set({ ...this.pick(), [vehicleId]: driverId }); }
  taken(driverId: number, vehicleId: number): boolean { return Object.entries(this.pick()).some(([v, d]) => d === driverId && Number(v) !== vehicleId); }
  resultFor(vehicleId: number) { return this.result()?.items.find((i) => i.vehicleId === vehicleId); }

  run(): void {
    this.busy.set(true);
    const end = this.type === 'Permanent' ? null : fromLocalInput(this.end);
    this.api.bulkAssign(this.pairs(), this.type, fromLocalInput(this.start), end, this.notify).subscribe({
      next: (r) => {
        this.busy.set(false); this.result.set(r);
        const ok = r.items.filter((i) => i.created).length;
        this.toast.show(`${ok} of ${r.items.length} assignment(s) created`, ok === r.items.length ? 'ok' : 'info');
        if (ok) this.done.emit();
      },
      error: () => this.busy.set(false),
    });
  }
}
