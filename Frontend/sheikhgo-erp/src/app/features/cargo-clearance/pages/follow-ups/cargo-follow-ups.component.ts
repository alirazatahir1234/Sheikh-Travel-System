import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from '../../../../core/services/auth.service';
import { CargoClearanceService } from '../../services/cargo-clearance.service';
import {
  CARGO_PERMISSIONS,
  CargoFollowUpTask,
  CargoShipmentListItem,
  CargoTaskPriority,
  CargoTaskStatus,
} from '../../models/cargo-clearance.models';

@Component({
  selector: 'app-cargo-follow-ups',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  styleUrl: '../../cargo-clearance.scss',
  template: `
    <div class="container-fluid py-3">
      <div class="d-flex flex-wrap justify-content-between align-items-center mb-3 gap-2">
        <div>
          <h4 class="mb-1 fw-bold">Follow-ups &amp; Operational Tasks</h4>
          <p class="text-muted mb-0 small">Importer, Freight Partner &amp; Customs Agent Follow-ups</p>
        </div>
        <div class="d-flex gap-2">
          <a routerLink="/cargo-clearance" class="btn btn-outline-secondary btn-sm">Dashboard</a>
          @if (canManage) {
            <button class="btn btn-primary btn-sm" (click)="showForm = !showForm">
              {{ showForm ? 'Close Form' : '+ New Follow-up' }}
            </button>
          }
        </div>
      </div>

      @if (errorMessage) {
        <div class="alert alert-danger py-2 px-3 small d-flex justify-content-between align-items-center mb-3">
          <span>{{ errorMessage }}</span>
          <button type="button" class="btn-close btn-sm" (click)="errorMessage = ''"></button>
        </div>
      }

      @if (showForm && canManage) {
        <div class="card border-0 shadow-sm mb-4">
          <div class="card-body">
            <h6 class="fw-semibold mb-3">Create Follow-up Task</h6>
            <div class="row g-2">
              <div class="col-md-3">
                <label class="form-label small">Shipment *</label>
                <select class="form-select form-select-sm" [(ngModel)]="form.shipmentId">
                  <option [ngValue]="0">Select shipment...</option>
                  @for (s of shipments; track s.id) {
                    <option [ngValue]="s.id">{{ s.shipmentNo }} — {{ s.importerName }}</option>
                  }
                </select>
              </div>
              <div class="col-md-4">
                <label class="form-label small">Task Title *</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.taskTitle" placeholder="Collect original B/L & packing list" />
              </div>
              <div class="col-md-2">
                <label class="form-label small">Target Party *</label>
                <select class="form-select form-select-sm" [(ngModel)]="form.targetParty">
                  <option value="Importer">Importer</option>
                  <option value="FreightPartner">Freight Partner</option>
                  <option value="CustomsAgent">Customs Agent</option>
                  <option value="Transporter">Transporter</option>
                </select>
              </div>
              <div class="col-md-1">
                <label class="form-label small">Priority</label>
                <select class="form-select form-select-sm" [(ngModel)]="form.priority">
                  <option value="Low">Low</option>
                  <option value="Normal">Normal</option>
                  <option value="High">High</option>
                  <option value="Urgent">Urgent</option>
                </select>
              </div>
              <div class="col-md-2">
                <label class="form-label small">Due Date</label>
                <input type="date" class="form-control form-control-sm" [(ngModel)]="form.dueDate" />
              </div>
              <div class="col-md-10">
                <input class="form-control form-control-sm" [(ngModel)]="form.remarks" placeholder="Remarks (optional)" />
              </div>
              <div class="col-md-2">
                <button class="btn btn-success btn-sm w-100" (click)="saveFollowUp()" [disabled]="saving">
                  {{ saving ? 'Saving...' : 'Create Task' }}
                </button>
              </div>
            </div>
          </div>
        </div>
      }

      <div class="card border-0 shadow-sm">
        <div class="card-header bg-white d-flex gap-2">
          <select class="form-select form-select-sm w-auto" [(ngModel)]="statusFilter" (ngModelChange)="load()">
            <option value="">All Statuses</option>
            <option value="Open">Open</option>
            <option value="InProgress">In Progress</option>
            <option value="Completed">Completed</option>
          </select>
        </div>
        <div class="table-responsive">
          <table class="table table-hover align-middle mb-0">
            <thead class="table-light">
              <tr>
                <th>Shipment</th>
                <th>Task</th>
                <th>Target Party</th>
                <th>Priority</th>
                <th>Due Date</th>
                <th>Status</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              @for (t of tasks; track t.id) {
                <tr>
                  <td>
                    <a [routerLink]="['/cargo-clearance/shipments', t.shipmentId]" class="text-decoration-none fw-semibold">
                      {{ t.shipmentNo || ('#' + t.shipmentId) }}
                    </a>
                  </td>
                  <td>{{ t.taskTitle }}</td>
                  <td class="small">{{ t.targetParty }}</td>
                  <td><span class="badge bg-warning-subtle text-dark">{{ t.priority }}</span></td>
                  <td class="small">
                    {{ t.dueDate ? (t.dueDate | date: 'mediumDate') : '—' }}
                    @if (isOverdue(t)) {
                      <span class="badge bg-danger ms-1">Overdue</span>
                    }
                  </td>
                  <td>
                    <span
                      class="badge"
                      [class.bg-success]="t.status === 'Completed'"
                      [class.bg-info-subtle]="t.status !== 'Completed'"
                      [class.text-dark]="t.status !== 'Completed'">
                      {{ t.status }}
                    </span>
                  </td>
                  <td>
                    @if (canManage && t.status !== 'Completed') {
                      <button class="btn btn-outline-success btn-sm" (click)="markComplete(t.id)">Complete</button>
                    }
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="7" class="text-center text-muted py-4">No follow-up tasks found.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `,
})
export class CargoFollowUpsComponent implements OnInit {
  private readonly cargoService = inject(CargoClearanceService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);

  readonly canManage = this.auth.hasPermission(CARGO_PERMISSIONS.manage);

  tasks: CargoFollowUpTask[] = [];
  shipments: CargoShipmentListItem[] = [];
  statusFilter = '';
  showForm = false;
  saving = false;
  errorMessage = '';

  form = {
    shipmentId: 0,
    taskTitle: '',
    targetParty: 'Importer',
    priority: 'Normal' as CargoTaskPriority,
    dueDate: new Date().toISOString().slice(0, 10),
    remarks: '',
  };

  ngOnInit(): void {
    this.load();
    this.cargoService
      .getShipments()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(list => (this.shipments = list));
  }

  load(): void {
    this.cargoService
      .getFollowUpTasks(undefined, this.statusFilter || undefined)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: list => (this.tasks = list),
        error: err => (this.errorMessage = this.extractError(err, 'Failed to load follow-up tasks.')),
      });
  }

  isOverdue(t: CargoFollowUpTask): boolean {
    if (!t.dueDate || t.status === 'Completed') return false;
    const due = new Date(t.dueDate);
    const today = new Date();
    today.setHours(0, 0, 0, 0);
    return due < today;
  }

  saveFollowUp(): void {
    if (!this.canManage) return;
    this.errorMessage = '';
    if (!this.form.shipmentId || !this.form.taskTitle.trim()) {
      this.errorMessage = 'Please select a shipment and enter a task title.';
      return;
    }
    this.saving = true;
    this.cargoService
      .createFollowUpTask({
        shipmentId: this.form.shipmentId,
        taskTitle: this.form.taskTitle.trim(),
        targetParty: this.form.targetParty,
        priority: this.form.priority,
        dueDate: this.form.dueDate || undefined,
        remarks: this.form.remarks || undefined,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.saving = false;
          this.showForm = false;
          this.form = {
            shipmentId: 0,
            taskTitle: '',
            targetParty: 'Importer',
            priority: 'Normal' as CargoTaskPriority,
            dueDate: new Date().toISOString().slice(0, 10),
            remarks: '',
          };
          this.load();
        },
        error: err => {
          this.saving = false;
          this.errorMessage = this.extractError(err, 'Failed to create follow-up task.');
        },
      });
  }

  markComplete(taskId: number): void {
    if (!this.canManage) return;
    this.errorMessage = '';
    this.cargoService
      .updateFollowUpStatus(taskId, 'Completed' as CargoTaskStatus)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.load(),
        error: err => (this.errorMessage = this.extractError(err, 'Failed to update follow-up status.')),
      });
  }

  private extractError(err: unknown, fallback: string): string {
    const e = err as { error?: { detail?: string; title?: string; message?: string; errors?: Record<string, string[]> } };
    if (e?.error?.errors) {
      const first = Object.values(e.error.errors).flat()[0];
      if (first) return first;
    }
    return e?.error?.detail || e?.error?.message || e?.error?.title || fallback;
  }
}
