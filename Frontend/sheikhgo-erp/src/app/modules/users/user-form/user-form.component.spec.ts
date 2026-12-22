import { Component, Input, NO_ERRORS_SCHEMA, forwardRef } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ControlValueAccessor, NG_VALUE_ACCESSOR, ReactiveFormsModule } from '@angular/forms';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { TenantConfigService } from '../../../core/services/tenant-config.service';
import { UserService } from '../../../core/services/user.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { UserFormComponent } from './user-form.component';

const DRAFT_KEY = 'sheikhgo-user-form-draft';

/** Stands in for the shared company picker so the form control has a value accessor. */
@Component({
  standalone: false,
  selector: 'app-company-select',
  template: '',
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => CompanySelectStubComponent), multi: true }]
})
class CompanySelectStubComponent implements ControlValueAccessor {
  @Input() readonlyMode = false;
  @Input() lockedLabel = '';
  writeValue(): void {}
  registerOnChange(): void {}
  registerOnTouched(): void {}
  setDisabledState(): void {}
}

describe('UserFormComponent — Enable MFA', () => {
  let fixture: ComponentFixture<UserFormComponent>;

  beforeEach(async () => {
    localStorage.removeItem(DRAFT_KEY);
    await TestBed.configureTestingModule({
      declarations: [UserFormComponent, CompanySelectStubComponent],
      imports: [ReactiveFormsModule, MatCheckboxModule],
      providers: [
        { provide: UserService, useValue: {} },
        {
          provide: PlatformService,
          useValue: { getWorkspaceCatalog: () => of([]), getDashboardCatalog: () => of([]) }
        },
        { provide: AuthService, useValue: { getCurrentUser: () => ({ tenantId: null, roles: [] }) } },
        { provide: TenantConfigService, useValue: { loadBranding: () => of(null) } },
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({})) } },
        { provide: Router, useValue: { navigate: jasmine.createSpy('navigate') } },
        { provide: UiToastService, useValue: jasmine.createSpyObj('UiToastService', ['success', 'error']) }
      ],
      schemas: [NO_ERRORS_SCHEMA]
    }).compileComponents();
  });

  afterEach(() => localStorage.removeItem(DRAFT_KEY));

  function open(): void {
    fixture = TestBed.createComponent(UserFormComponent);
    fixture.detectChanges();
  }

  /** The checkbox input whose label reads "Enable MFA". */
  function mfaBox(): HTMLInputElement {
    const hosts = Array.from(fixture.nativeElement.querySelectorAll('mat-checkbox')) as HTMLElement[];
    const host = hosts.find(h => (h.textContent ?? '').includes('Enable MFA'));
    const input = host?.querySelector('input[type="checkbox"]') as HTMLInputElement | null | undefined;
    if (!input) throw new Error('Enable MFA checkbox not rendered');
    return input;
  }

  it('is shown switched off and cannot be ticked, because multi-factor sign-in is not built', () => {
    open();

    const box = mfaBox();
    expect(box.disabled).withContext('a ticked box would tell the company MFA is on').toBeTrue();
    expect(box.checked).toBeFalse();
    expect(box.getAttribute('aria-describedby')).toBe('user-mfa-unavailable');
    expect(fixture.nativeElement.querySelector('#user-mfa-unavailable')?.textContent).toContain('Not available yet');
  });

  it('stays switched off when a draft saved with it ticked is restored', () => {
    localStorage.setItem(DRAFT_KEY, JSON.stringify({
      form: { fullName: 'Draft User', enableMfa: true },
      selectedRoleIds: [],
      currentStep: 0
    }));

    open();

    expect(fixture.componentInstance.form.get('fullName')?.value).withContext('the draft was restored').toBe('Draft User');
    expect(mfaBox().checked).toBeFalse();
    expect(mfaBox().disabled).toBeTrue();
  });
});
