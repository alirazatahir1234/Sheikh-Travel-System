import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FleetApi } from '../core/fleet-api.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from './ui';

const MAX = 10 * 1024 * 1024;
const TYPES = ['application/pdf', 'image/jpeg', 'image/png', 'image/webp'];

/** "+ Upload" for vehicle and driver documents. Uploaded docs go to Pending until an admin verifies them. */
@Component({
  selector: 'sg-doc-upload-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DialogComponent, FormsModule],
  template: `
    <sg-dialog [title]="'Upload ' + label().toLowerCase()" (closed)="closed.emit()">
      <label class="field">File (PDF, JPG, PNG · max 10 MB)
        <input type="file" accept=".pdf,image/jpeg,image/png,image/webp" capture="environment" (change)="pick($event)" />
      </label>
      @if (error()) { <div class="banner bad">{{ error() }}</div> }
      @if (hasExpiry()) { <label class="field">Expires on<input type="date" [(ngModel)]="expires" /></label> }
      <ng-container foot>
        <button type="button" class="btn" (click)="closed.emit()">Cancel</button>
        <button type="button" class="btn primary" [disabled]="!file() || busy()" (click)="upload()">{{ busy() ? 'Uploading…' : 'Upload' }}</button>
      </ng-container>
    </sg-dialog>`,
})
export class DocUploadDialogComponent {
  private api = inject(FleetApi);
  private toast = inject(ToastService);

  owner = input.required<'vehicle' | 'driver'>();
  ownerId = input.required<number>();
  docType = input.required<string>();
  label = input.required<string>();
  hasExpiry = input(true);
  closed = output<void>();
  uploaded = output<void>();

  file = signal<File | null>(null);
  error = signal<string | null>(null);
  busy = signal(false);
  expires = '';

  pick(e: Event): void {
    const f = (e.target as HTMLInputElement).files?.[0] ?? null;
    this.error.set(null);
    if (f && f.size > MAX) { this.error.set('File is larger than 10 MB.'); this.file.set(null); return; }
    if (f && !TYPES.includes(f.type)) { this.error.set('Use a PDF, JPG or PNG file.'); this.file.set(null); return; }
    this.file.set(f);
  }

  upload(): void {
    const f = this.file(); if (!f) return;
    this.busy.set(true);
    const exp = this.expires || null;
    const call = this.owner() === 'vehicle'
      ? this.api.uploadVehicleFile(this.ownerId(), this.docType(), f, exp)
      : this.api.uploadDriverFile(this.ownerId(), this.docType(), f, exp);
    call.subscribe({
      next: () => { this.busy.set(false); this.toast.show(`${this.label()} uploaded · pending verification`); this.uploaded.emit(); },
      error: () => this.busy.set(false),
    });
  }
}
