import { HttpErrorResponse } from '@angular/common/http';
import { Component, Inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { UserService } from '../../../core/services/user.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';

export interface ResetUserPasswordDialogData {
  userId: number;
  fullName: string;
  email: string;
  companyName?: string | null;
}

export interface ResetUserPasswordDialogResult {
  reset: boolean;
  generated?: boolean;
}

export type UserPasswordResetMode = 'random' | 'custom';

@Component({
  standalone: false,
  selector: 'app-reset-user-password-dialog',
  templateUrl: './reset-user-password-dialog.component.html',
  styleUrls: ['./reset-user-password-dialog.component.scss']
})
export class ResetUserPasswordDialogComponent {
  mode: UserPasswordResetMode = 'random';
  customPassword = '';
  hidePassword = true;
  touched = false;
  submitting = false;
  errorMessage: string | null = null;

  completedPassword: string | null = null;
  wasGenerated = true;
  copied = false;

  constructor(
    private dialogRef: MatDialogRef<ResetUserPasswordDialogComponent, ResetUserPasswordDialogResult>,
    @Inject(MAT_DIALOG_DATA) public data: ResetUserPasswordDialogData,
    private userService: UserService,
    private toast: UiToastService
  ) {}

  get customPasswordProblem(): string | null {
    if (this.mode !== 'custom') return null;
    if (!this.customPassword) return 'Password is required.';
    if (!this.customPassword.trim()) return 'Password cannot be blank.';
    if (this.customPassword.length < 6) return 'Password must be at least 6 characters.';
    if (this.customPassword.length > 128) return 'Password must be at most 128 characters.';
    return null;
  }

  get canSubmit(): boolean {
    if (this.submitting) return false;
    return this.mode === 'random' || this.customPasswordProblem === null;
  }

  setMode(next: UserPasswordResetMode): void {
    if (this.submitting) return;
    this.mode = next;
    this.errorMessage = null;
  }

  onPasswordInput(): void {
    this.touched = true;
    this.errorMessage = null;
  }

  prefillGeneratedPassword(): void {
    this.customPassword = this.buildClientRandomPassword();
    this.hidePassword = false;
    this.touched = true;
    this.errorMessage = null;
  }

  submit(): void {
    this.touched = true;
    if (!this.canSubmit) return;

    this.submitting = true;
    this.errorMessage = null;
    const newPassword = this.mode === 'custom' ? this.customPassword : null;

    this.userService.resetPassword(this.data.userId, newPassword).subscribe({
      next: res => {
        this.submitting = false;
        this.wasGenerated = res?.generated ?? (this.mode === 'random');
        this.completedPassword = res?.temporaryPassword || (newPassword ?? '');
        this.toast.success(
          this.wasGenerated
            ? 'Temporary password generated.'
            : 'Custom password set successfully.'
        );
      },
      error: (err: unknown) => {
        this.submitting = false;
        this.errorMessage = this.extractError(err);
      }
    });
  }

  async copyCompletedPassword(): Promise<void> {
    if (!this.completedPassword) return;
    try {
      await navigator.clipboard.writeText(this.completedPassword);
      this.copied = true;
      this.toast.success('Password copied to clipboard.');
    } catch {
      this.toast.error('Could not copy automatically. Select the password and copy manually.');
    }
  }

  close(): void {
    if (this.submitting) return;
    this.dialogRef.close(
      this.completedPassword
        ? { reset: true, generated: this.wasGenerated }
        : { reset: false }
    );
  }

  private extractError(err: unknown): string {
    if (err instanceof HttpErrorResponse) {
      const payload = err.error;
      if (typeof payload?.message === 'string' && payload.message.trim()) {
        return payload.message;
      }
      if (Array.isArray(payload?.errors) && payload.errors.length > 0) {
        return String(payload.errors[0]);
      }
    }
    return 'Password reset failed. Please try again.';
  }

  private buildClientRandomPassword(): string {
    const upper = 'ABCDEFGHJKLMNPQRSTUVWXYZ';
    const lower = 'abcdefghijkmnopqrstuvwxyz';
    const digits = '23456789';
    const symbols = '!@#$%';
    const all = upper + lower + digits + symbols;
    const pick = (pool: string): string => {
      const arr = new Uint32Array(1);
      crypto.getRandomValues(arr);
      return pool[arr[0] % pool.length];
    };
    const chars = [pick(upper), pick(lower), pick(digits), pick(symbols)];
    for (let i = 4; i < 12; i++) {
      chars.push(pick(all));
    }
    for (let i = chars.length - 1; i > 0; i--) {
      const arr = new Uint32Array(1);
      crypto.getRandomValues(arr);
      const j = arr[0] % (i + 1);
      [chars[i], chars[j]] = [chars[j], chars[i]];
    }
    return chars.join('');
  }
}
