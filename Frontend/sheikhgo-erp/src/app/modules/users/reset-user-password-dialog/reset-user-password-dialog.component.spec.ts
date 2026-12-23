import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FormsModule } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { of } from 'rxjs';
import { UserService } from '../../../core/services/user.service';
import { UiButtonComponent } from '../../../shared/components/ui/button/ui-button.component';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import {
  ResetUserPasswordDialogComponent,
  ResetUserPasswordDialogData
} from './reset-user-password-dialog.component';

describe('ResetUserPasswordDialogComponent', () => {
  let component: ResetUserPasswordDialogComponent;
  let fixture: ComponentFixture<ResetUserPasswordDialogComponent>;
  let resetPasswordSpy: jasmine.Spy;
  let closeSpy: jasmine.Spy;
  let toastSuccessSpy: jasmine.Spy;

  const dialogData: ResetUserPasswordDialogData = {
    userId: 19,
    fullName: 'Bilal Sheikh',
    email: 'bilal@fleet.example',
    companyName: 'Sheikh Fleet'
  };

  beforeEach(async () => {
    resetPasswordSpy = jasmine.createSpy('resetPassword');
    closeSpy = jasmine.createSpy('close');
    toastSuccessSpy = jasmine.createSpy('success');

    await TestBed.configureTestingModule({
      declarations: [ResetUserPasswordDialogComponent],
      imports: [FormsModule, MatButtonModule, MatIconModule, UiButtonComponent],
      providers: [
        { provide: MAT_DIALOG_DATA, useValue: dialogData },
        { provide: MatDialogRef, useValue: { close: closeSpy } },
        { provide: UserService, useValue: { resetPassword: resetPasswordSpy } },
        { provide: UiToastService, useValue: { success: toastSuccessSpy, error: jasmine.createSpy('error') } }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(ResetUserPasswordDialogComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('generates a random temporary password by default and shows it once', () => {
    resetPasswordSpy.and.returnValue(of({ temporaryPassword: 'Ab3$xyzPQRst', generated: true }));

    component.submit();
    fixture.detectChanges();

    expect(resetPasswordSpy).toHaveBeenCalledOnceWith(19, null);
    expect(component.completedPassword).toBe('Ab3$xyzPQRst');
    expect(component.wasGenerated).toBeTrue();
    expect(fixture.nativeElement.querySelector('.rp-result__code')?.textContent).toContain('Ab3$xyzPQRst');

    component.close();
    expect(closeSpy).toHaveBeenCalledOnceWith({ reset: true, generated: true });
  });

  it('validates custom password length and submits a caller-supplied custom password', () => {
    component.setMode('custom');
    component.customPassword = '123';
    expect(component.canSubmit).toBeFalse();

    component.submit();
    expect(resetPasswordSpy).not.toHaveBeenCalled();

    resetPasswordSpy.and.returnValue(of({ temporaryPassword: 'CustomPass#2026', generated: false }));
    component.customPassword = 'CustomPass#2026';
    expect(component.canSubmit).toBeTrue();

    component.submit();
    fixture.detectChanges();

    expect(resetPasswordSpy).toHaveBeenCalledOnceWith(19, 'CustomPass#2026');
    expect(component.completedPassword).toBe('CustomPass#2026');
    expect(component.wasGenerated).toBeFalse();

    component.close();
    expect(closeSpy).toHaveBeenCalledOnceWith({ reset: true, generated: false });
  });
});
