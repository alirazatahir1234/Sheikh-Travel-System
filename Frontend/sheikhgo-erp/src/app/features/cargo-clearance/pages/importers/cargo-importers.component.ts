import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from '../../../../core/services/auth.service';
import { CargoClearanceService } from '../../services/cargo-clearance.service';
import {
  CARGO_PERMISSIONS,
  CargoImporter,
  CreateCargoImporterRequest,
} from '../../models/cargo-clearance.models';

@Component({
  selector: 'app-cargo-importers',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  styleUrl: '../../cargo-clearance.scss',
  template: `
    <div class="container-fluid py-3">
      <div class="d-flex flex-wrap justify-content-between align-items-center mb-3 gap-2">
        <div>
          <h4 class="mb-1 fw-bold">Importers (CRM)</h4>
          <p class="text-muted mb-0 small">Dedicated Cargo.Importers registry (isolated from Fleet Customers)</p>
        </div>
        <div class="d-flex gap-2">
          <a routerLink="/cargo-clearance" class="btn btn-outline-secondary btn-sm">Dashboard</a>
          @if (canManage) {
            <button class="btn btn-primary btn-sm" (click)="toggleNewForm()">
              {{ showForm ? 'Close Form' : '+ New Importer' }}
            </button>
          }
        </div>
      </div>

      @if (errorMessage) {
        <div class="alert alert-danger mb-3" role="alert">
          <div class="d-flex align-items-center gap-2">
            <span aria-hidden="true">&#9888;</span>
            <span>{{ errorMessage }}</span>
          </div>
          <div class="d-inline-flex align-items-center gap-2">
            @if (loadFailed) {
              <button type="button" class="btn btn-outline-danger btn-sm" (click)="load()">Retry</button>
            }
            <button type="button" class="btn-close" aria-label="Dismiss" (click)="errorMessage = ''"></button>
          </div>
        </div>
      }

      @if (showForm && canManage) {
        <div class="card border-0 shadow-sm mb-4">
          <div class="card-body">
            <h6 class="fw-semibold mb-3">{{ editingId ? 'Edit Importer (' + form.importerCode + ')' : 'Register New Importer' }}</h6>
            <div class="row g-3">
              <div class="col-md-3">
                <label class="form-label small">Importer Code *</label>
                <input
                  class="form-control form-control-sm"
                  [(ngModel)]="form.importerCode"
                  [disabled]="editingId !== null"
                  placeholder="IMP-001" />
              </div>
              <div class="col-md-5">
                <label class="form-label small">Company Name *</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.companyName" placeholder="Al-Noor Trading Co." />
              </div>
              <div class="col-md-4">
                <label class="form-label small">Contact Person</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.contactPerson" />
              </div>
              <div class="col-md-3">
                <label class="form-label small">NTN</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.ntn" />
              </div>
              <div class="col-md-3">
                <label class="form-label small">STRN</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.strn" />
              </div>
              <div class="col-md-3">
                <label class="form-label small">CNIC</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.cnic" />
              </div>
              <div class="col-md-3">
                <label class="form-label small">WhatsApp</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.whatsApp" />
              </div>
              <div class="col-md-3">
                <label class="form-label small">City</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.city" placeholder="Karachi / Sialkot / Lahore" />
              </div>
              <div class="col-md-3">
                <label class="form-label small">Currency</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.currencyCode" />
              </div>
              @if (canFinanceManage) {
                <div class="col-md-3">
                  <label class="form-label small">Credit Limit</label>
                  <input type="number" class="form-control form-control-sm" [(ngModel)]="form.creditLimit" />
                </div>
              }
              @if (editingId !== null) {
                <div class="col-md-3 d-flex align-items-end">
                  <div class="form-check mb-1">
                    <input class="form-check-input" type="checkbox" id="impActive" [(ngModel)]="formIsActive" />
                    <label class="form-check-label small" for="impActive">Active</label>
                  </div>
                </div>
              }
            </div>
            <div class="mt-3 d-flex gap-2">
              <button class="btn btn-success btn-sm" (click)="saveImporter()" [disabled]="saving">
                {{ saving ? 'Saving...' : (editingId ? 'Update Importer' : 'Save Importer') }}
              </button>
              <button class="btn btn-outline-secondary btn-sm" (click)="cancelForm()" [disabled]="saving">Cancel</button>
            </div>
          </div>
        </div>
      }

      <div class="card border-0 shadow-sm">
        <div class="card-header bg-white d-flex justify-content-between align-items-center">
          <input
            class="form-control form-control-sm w-auto"
            style="min-width: 260px;"
            [(ngModel)]="search"
            (ngModelChange)="load()"
            placeholder="Search by code, name, or NTN..." />
        </div>
        <div class="table-responsive">
          <table class="table table-hover align-middle mb-0">
            <thead class="table-light">
              <tr>
                <th>Code</th>
                <th>Company</th>
                <th>NTN / STRN</th>
                <th>CNIC</th>
                <th>City</th>
                @if (canFinanceView) { <th>Credit Limit</th> }
                <th>Status</th>
                <th class="text-end">Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (imp of importers; track imp.id) {
                <tr>
                  <td class="fw-semibold">{{ imp.importerCode }}</td>
                  <td>
                    <div>{{ imp.companyName }}</div>
                    <div class="small text-muted">{{ imp.contactPerson || '—' }} &middot; {{ imp.whatsApp || imp.mobile || '—' }}</div>
                  </td>
                  <td class="small">{{ imp.ntn || '—' }} / {{ imp.strn || '—' }}</td>
                  <td class="small font-monospace">{{ imp.maskedCnic || '—' }}</td>
                  <td>{{ imp.city || '—' }}</td>
                  @if (canFinanceView) {
                    <td>{{ imp.creditLimit | currency: imp.currencyCode : 'code' : '1.0-2' }}</td>
                  }
                  <td>
                    <span class="badge" [class.bg-success]="imp.isActive" [class.bg-secondary]="!imp.isActive">
                      {{ imp.isActive ? 'Active' : 'Inactive' }}
                    </span>
                  </td>
                  <td class="text-end">
                    <div class="d-inline-flex gap-1">
                      @if (canManage) {
                        <button class="btn btn-outline-primary btn-sm" (click)="startEdit(imp)">Edit</button>
                        <button class="btn btn-outline-danger btn-sm" (click)="deleteImporter(imp)">Delete</button>
                      }
                    </div>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td [attr.colspan]="canFinanceView ? 8 : 7" class="text-center py-4">
                    @if (loadFailed) {
                      <div class="text-danger fw-semibold mb-2">Unable to load importers.</div>
                      <button type="button" class="btn btn-outline-danger btn-sm" (click)="load()">Retry</button>
                    } @else {
                      <span class="text-muted">No importers found.</span>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `,
})
export class CargoImportersComponent implements OnInit {
  private readonly cargoService = inject(CargoClearanceService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);

  readonly canManage = this.auth.hasPermission(CARGO_PERMISSIONS.manage);
  readonly canFinanceView = this.auth.hasPermission(CARGO_PERMISSIONS.financeView);
  readonly canFinanceManage = this.auth.hasPermission(CARGO_PERMISSIONS.financeManage);

  importers: CargoImporter[] = [];
  search = '';
  showForm = false;
  saving = false;
  editingId: number | null = null;
  formIsActive = true;
  errorMessage = '';
  loadFailed = false;

  form: CreateCargoImporterRequest = this.createEmptyForm();

  ngOnInit(): void {
    this.load();
  }

  private createEmptyForm(): CreateCargoImporterRequest {
    return {
      importerCode: '',
      companyName: '',
      contactPerson: '',
      ntn: '',
      strn: '',
      cnic: '',
      email: '',
      mobile: '',
      whatsApp: '',
      address: '',
      city: '',
      country: 'Pakistan',
      customerType: 'Company',
      creditLimit: 0,
      currencyCode: 'PKR',
      paymentTermsDays: 0,
    };
  }

  toggleNewForm(): void {
    if (!this.canManage) return;
    if (this.showForm) {
      this.cancelForm();
      return;
    }
    this.editingId = null;
    this.formIsActive = true;
    this.form = this.createEmptyForm();
    this.errorMessage = '';
    this.showForm = true;
  }

  cancelForm(): void {
    this.showForm = false;
    this.editingId = null;
    this.errorMessage = '';
    this.form = this.createEmptyForm();
  }

  startEdit(imp: CargoImporter): void {
    if (!this.canManage) return;
    this.editingId = imp.id;
    this.formIsActive = imp.isActive;
    this.errorMessage = '';
    this.form = {
      importerCode: imp.importerCode,
      companyName: imp.companyName,
      contactPerson: imp.contactPerson ?? '',
      ntn: imp.ntn ?? '',
      strn: imp.strn ?? '',
      cnic: '',
      email: imp.email ?? '',
      mobile: imp.mobile ?? '',
      whatsApp: imp.whatsApp ?? '',
      address: imp.address ?? '',
      city: imp.city ?? '',
      country: imp.country || 'Pakistan',
      customerType: imp.customerType || 'Company',
      creditLimit: imp.creditLimit ?? 0,
      currencyCode: imp.currencyCode || 'PKR',
      paymentTermsDays: imp.paymentTermsDays ?? 0,
    };
    this.showForm = true;
  }

  load(): void {
    this.loadFailed = false;
    this.cargoService
      .getImporters(this.search || undefined)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: list => {
          this.importers = list;
          this.loadFailed = false;
          this.errorMessage = '';
        },
        error: err => {
          this.importers = [];
          this.loadFailed = true;
          this.errorMessage = this.extractError(err, 'Failed to load importers.');
        },
      });
  }

  saveImporter(): void {
    if (!this.canManage) return;
    this.errorMessage = '';
    if (!this.form.importerCode.trim() || !this.form.companyName.trim()) {
      this.errorMessage = 'Importer Code and Company Name are required.';
      return;
    }
    if ((this.form.creditLimit ?? 0) < 0) {
      this.errorMessage = 'Credit limit cannot be negative.';
      return;
    }

    this.saving = true;
    if (this.editingId !== null) {
      const { importerCode: _code, ...updateBody } = this.form;
      this.cargoService
        .updateImporter(this.editingId, { ...updateBody, isActive: this.formIsActive })
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: () => {
            this.saving = false;
            this.cancelForm();
            this.load();
          },
          error: err => {
            this.saving = false;
            this.errorMessage = this.extractError(err, 'Failed to update importer.');
          },
        });
      return;
    }

    this.cargoService
      .createImporter(this.form)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.saving = false;
          this.cancelForm();
          this.load();
        },
        error: err => {
          this.saving = false;
          this.errorMessage = this.extractError(err, 'Failed to save importer.');
        },
      });
  }

  deleteImporter(imp: CargoImporter): void {
    if (!this.canManage) return;
    if (!confirm(`Delete importer "${imp.companyName}" (${imp.importerCode})?`)) return;
    this.errorMessage = '';
    this.cargoService
      .deleteImporter(imp.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.load(),
        error: err => (this.errorMessage = this.extractError(err, 'Failed to delete importer.')),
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
