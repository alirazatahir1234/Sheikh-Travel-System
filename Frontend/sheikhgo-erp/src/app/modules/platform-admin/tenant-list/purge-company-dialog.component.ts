import { DecimalPipe } from '@angular/common';
import { Component, Inject, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { TenantPurgePreview } from '../../../core/models/platform.model';
import { PlatformService } from '../../../core/services/platform.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';

export interface PurgeCompanyDialogData {
  id: number;
  name: string;
}

/**
 * Shows what a permanent delete removes and keeps, then asks for the company name.
 * Closes with the typed name, or nothing on cancel. The button stays off while anything blocks the delete.
 */
@Component({
  selector: 'app-purge-company-dialog',
  imports: [DecimalPipe, FormsModule, MatButtonModule, MatDialogModule],
  template: `
    <h2 mat-dialog-title>Delete company permanently</h2>
    <mat-dialog-content>
      <p class="warn"><b>This cannot be undone.</b> All of <b>{{ data.name }}</b>'s data is deleted: users, vehicles,
        drivers, trips, bookings, GPS history and files. SheikhGo's invoices, payments and subscription history for
        this company, and the audit log, are kept.</p>

      @if (loading) {
        <p class="muted">Counting what will be deleted…</p>
      } @else if (loadError) {
        <p class="error">{{ loadError }}</p>
      } @else if (preview) {
        @if (preview.protectedReason) {
          <p class="error">{{ preview.protectedReason }}</p>
        }
        @for (b of preview.blockers; track b) {
          <p class="error">{{ b }}</p>
        }
        @if (preview.purgeError) {
          <p class="error">The last attempt stopped: {{ preview.purgeError }}</p>
        }

        <h3>Deleted ({{ preview.rowsToDelete | number }} rows)</h3>
        <table>
          @for (t of preview.deleted; track t.table) {
            <tr><td>{{ t.table }}</td><td class="num">{{ t.rows | number }}</td></tr>
          } @empty {
            <tr><td colspan="2" class="muted">Nothing left to delete.</td></tr>
          }
        </table>

        @if (preview.kept.length) {
          <h3>Kept</h3>
          <table>
            @for (t of preview.kept; track t.table) {
              <tr><td>{{ t.table }}</td><td class="num">{{ t.rows | number }}</td></tr>
            }
          </table>
        }

        @if (preview.linksCleared.length) {
          <h3>Links emptied on records that stay</h3>
          <table>
            @for (t of preview.linksCleared; track t.table) {
              <tr><td>{{ t.table }}</td><td class="num">{{ t.rows | number }}</td></tr>
            }
          </table>
        }

        <label for="purge-company-name">Type the company name to confirm</label>
        <input id="purge-company-name" type="text" autocomplete="off"
               [(ngModel)]="typed" (keyup.enter)="confirm()" [disabled]="!canRun">
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" (click)="cancel()">Cancel</button>
      <button mat-raised-button color="warn" type="button" [disabled]="!canConfirm" (click)="confirm()">
        Delete permanently
      </button>
    </mat-dialog-actions>
  `,
  styles: [`
    p { margin: 0 0 12px; color: #475569; line-height: 1.5; }
    p.warn { color: #991b1b; }
    p.error { color: #b91c1c; background: #fef2f2; border-radius: 6px; padding: 8px 10px; }
    .muted { color: #94a3b8; }
    h3 { margin: 16px 0 6px; font-size: 14px; color: #0f172a; }
    table { width: 100%; border-collapse: collapse; font-size: 13px; }
    td { padding: 4px 0; border-bottom: 1px solid #f1f5f9; }
    td.num { text-align: right; font-variant-numeric: tabular-nums; }
    label { display: block; margin: 16px 0 6px; font-size: 13px; color: #475569; }
    input { width: 100%; box-sizing: border-box; padding: 9px 12px; border: 1px solid #cbd5e1; border-radius: 8px; font: inherit; }
    mat-dialog-actions { padding: 16px 24px; }
  `]
})
export class PurgeCompanyDialogComponent implements OnInit {
  typed = '';
  loading = true;
  loadError = '';
  preview: TenantPurgePreview | null = null;

  constructor(
    private dialogRef: MatDialogRef<PurgeCompanyDialogComponent, string>,
    private platform: PlatformService,
    @Inject(MAT_DIALOG_DATA) public data: PurgeCompanyDialogData
  ) {}

  ngOnInit(): void {
    this.platform.getTenantPurgePreview(this.data.id).subscribe({
      next: preview => {
        this.preview = preview;
        this.loading = false;
      },
      error: err => {
        this.loadError = apiErrorMessage(err, 'Could not load what would be deleted.');
        this.loading = false;
      }
    });
  }

  /** Nothing blocks the delete. */
  get canRun(): boolean {
    return !!this.preview && !this.preview.protectedReason && this.preview.blockers.length === 0;
  }

  /** Same rule as the server: spaces around the name and letter case do not matter. */
  get matches(): boolean {
    return this.typed.trim().toLowerCase() === this.data.name.trim().toLowerCase();
  }

  get canConfirm(): boolean {
    return this.canRun && this.matches;
  }

  cancel(): void {
    this.dialogRef.close();
  }

  confirm(): void {
    if (this.canConfirm) this.dialogRef.close(this.typed.trim());
  }
}
