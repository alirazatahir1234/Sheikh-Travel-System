import { Component, Inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';

export interface DeleteCompanyDialogData {
  name: string;
}

/** Asks for the company's name before it is archived. Closes with the typed name, or nothing on cancel. */
@Component({
  selector: 'app-delete-company-dialog',
  imports: [FormsModule, MatButtonModule, MatDialogModule],
  template: `
    <h2 mat-dialog-title>Archive company</h2>
    <mat-dialog-content>
      <p><b>{{ data.name }}</b> will be hidden, its users will not be able to sign in and its GPS devices
        stop recording. Its data is kept: you can restore it from the “Archived” status filter, or delete it
        permanently from there.</p>
      <label for="delete-company-name">Type the company name to confirm</label>
      <input id="delete-company-name" type="text" autocomplete="off"
             [(ngModel)]="typed" (keyup.enter)="confirm()">
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" (click)="cancel()">Cancel</button>
      <button mat-raised-button color="warn" type="button" [disabled]="!matches" (click)="confirm()">
        Archive company
      </button>
    </mat-dialog-actions>
  `,
  styles: [`
    p { margin: 0 0 16px; color: #475569; line-height: 1.5; }
    label { display: block; margin-bottom: 6px; font-size: 13px; color: #475569; }
    input { width: 100%; box-sizing: border-box; padding: 9px 12px; border: 1px solid #cbd5e1; border-radius: 8px; font: inherit; }
    mat-dialog-actions { padding: 16px 24px; }
  `]
})
export class DeleteCompanyDialogComponent {
  typed = '';

  constructor(
    private dialogRef: MatDialogRef<DeleteCompanyDialogComponent, string>,
    @Inject(MAT_DIALOG_DATA) public data: DeleteCompanyDialogData
  ) {}

  /** Same rule as the server: spaces around the name and letter case do not matter. */
  get matches(): boolean {
    return this.typed.trim().toLowerCase() === this.data.name.trim().toLowerCase();
  }

  cancel(): void {
    this.dialogRef.close();
  }

  confirm(): void {
    if (this.matches) this.dialogRef.close(this.typed.trim());
  }
}
