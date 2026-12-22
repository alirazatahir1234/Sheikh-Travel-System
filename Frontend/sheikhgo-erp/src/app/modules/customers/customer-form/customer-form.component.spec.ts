import { NgZone } from '@angular/core';
import { fakeAsync, tick } from '@angular/core/testing';
import { FormBuilder } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { of, throwError } from 'rxjs';

import { Customer } from '../../../core/models/customer.model';
import { PagedResult } from '../../../core/models/common.model';
import { CustomerService } from '../../../core/services/customer.service';
import { GoogleMapsLoaderService } from '../../../core/services/google-maps-loader.service';
import { OcrService } from '../../../core/services/ocr.service';
import { OcrSettingsService } from '../../../core/services/ocr-settings.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { CustomerFormComponent } from './customer-form.component';

function customer(id: number, over: Partial<Customer> = {}): Customer {
  return {
    id,
    fullName: `Customer ${id}`,
    phone: '03001234567',
    email: null,
    isActive: true,
    createdAt: '2026-12-01T00:00:00Z',
    ...over
  };
}

function page(items: Customer[]): PagedResult<Customer> {
  return { items, totalCount: items.length, page: 1, pageSize: 20 } as PagedResult<Customer>;
}

describe('CustomerFormComponent', () => {
  let customers: jasmine.SpyObj<CustomerService>;
  let router: jasmine.SpyObj<Router>;
  let toast: jasmine.SpyObj<UiToastService>;
  let component: CustomerFormComponent;

  const valid = {
    fullName: 'Ahmed Khan',
    fatherOrHusbandName: '',
    phone: '03001234567',
    email: '',
    cnic: '',
    gender: '',
    dateOfBirth: '',
    nationality: '',
    address: ''
  };

  beforeEach(() => {
    customers = jasmine.createSpyObj<CustomerService>('CustomerService', ['getAll', 'getById', 'create', 'update']);
    customers.getAll.and.returnValue(of(page([])));
    customers.create.and.returnValue(of(41));
    customers.update.and.returnValue(of(true));
    router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error', 'warning', 'info']);

    component = new CustomerFormComponent(
      new FormBuilder(),
      customers,
      {} as OcrService,
      {} as OcrSettingsService,
      router,
      {} as ActivatedRoute,
      toast,
      {} as GoogleMapsLoaderService,
      {} as NgZone
    );
  });

  afterEach(() => component.ngOnDestroy());

  function errorsOf(field: string, value: string): Record<string, unknown> | null {
    component.form.patchValue({ ...valid, [field]: value });
    return component.form.get(field)!.errors;
  }

  describe('validation (QA R4-SEC-02, R4-SEC-03, R4-SEC-06)', () => {
    it('is valid with a name and a phone only', () => {
      component.form.patchValue(valid);
      expect(component.form.valid).toBeTrue();
    });

    it('refuses "12345" as a CNIC and does not call the API', () => {
      expect(errorsOf('cnic', '12345')).toEqual({ identityNumber: true });

      component.submit();

      expect(customers.create).not.toHaveBeenCalled();
      expect(component.form.get('cnic')!.touched).toBeTrue();
    });

    it('accepts what the OCR path fills in, and a foreign passport', () => {
      expect(errorsOf('cnic', '35201-1234567-1')).toBeNull();
      expect(errorsOf('cnic', 'AB1234567')).toBeNull();
      expect(errorsOf('phone', '+923001234567')).toBeNull();
    });

    it('refuses letters in the phone', () => {
      expect(errorsOf('phone', 'abcdefgh')).toEqual({ phone: true });
      expect(errorsOf('phone', '')).toEqual({ required: true });
    });

    it('refuses markup in the name fields and nationality', () => {
      expect(errorsOf('fullName', '<script>alert(1)</script>')).toEqual({ plainText: true });
      expect(errorsOf('fatherOrHusbandName', '<b>x</b>')).toEqual({ plainText: true });
      expect(errorsOf('nationality', 'Pakistani>')).toEqual({ plainText: true });
    });

    it('refuses values longer than their column', () => {
      expect(errorsOf('fullName', 'a'.repeat(101))?.['maxlength']).toBeTruthy();
      expect(errorsOf('fatherOrHusbandName', 'a'.repeat(201))?.['maxlength']).toBeTruthy();
      expect(errorsOf('phone', '+92 300 123 4567 (00)')?.['maxlength']).toBeTruthy();
      expect(errorsOf('email', `${'a'.repeat(191)}@gmail.com`)?.['maxlength']).toBeTruthy();
      expect(errorsOf('nationality', 'a'.repeat(121))?.['maxlength']).toBeTruthy();
      expect(errorsOf('address', 'a'.repeat(501))?.['maxlength']).toBeTruthy();
      expect(errorsOf('cnic', 'AB1234567890123456789')).toEqual({ identityNumber: true });
    });

    it('accepts values exactly as long as their column', () => {
      component.form.patchValue({
        ...valid,
        fullName: 'a'.repeat(100),
        fatherOrHusbandName: 'a'.repeat(200),
        phone: '+92 300 123 4567 (0)',
        email: `${'a'.repeat(64)}@${'b'.repeat(63)}.${'c'.repeat(63)}.${'d'.repeat(7)}`, // 200 characters
        nationality: 'a'.repeat(120),
        address: 'a'.repeat(500),
        cnic: '12345678901234567890'
      });
      expect(component.form.get('email')!.value.length).toBe(200);
      expect(component.form.valid).toBeTrue();
    });

    it('warns, without blocking, when a number is not a 13-digit CNIC', () => {
      component.form.patchValue({ ...valid, cnic: '123456789' });
      expect(component.form.valid).toBeTrue();
      expect(component.cnicIsNumericForeignId).toBeTrue();

      component.form.patchValue({ cnic: '3520112345671' });
      expect(component.cnicIsNumericForeignId).toBeFalse();
    });

    it('sends a CNIC typed without dashes in the stored format', () => {
      component.form.patchValue({ ...valid, cnic: ' 3520112345671 ' });

      component.submit();

      expect(customers.create).toHaveBeenCalledTimes(1);
      expect(customers.create.calls.mostRecent().args[0].customer.cnic).toBe('35201-1234567-1');
    });

    it('sends an empty CNIC as null', () => {
      component.form.patchValue(valid);

      component.submit();

      expect(customers.create.calls.mostRecent().args[0].customer.cnic).toBeNull();
    });
  });

  describe('possible duplicates (QA CUS-002, CUS-003)', () => {
    it('warns when another customer has the same phone written differently, and still saves', fakeAsync(() => {
      const other = customer(7, { fullName: 'Bilal Raza', phone: '+923001234567' });
      customers.getAll.and.returnValue(of(page([other])));

      component.form.patchValue(valid);
      tick(400);

      expect(customers.getAll).toHaveBeenCalledWith(1, 20, { search: '1234567' });
      expect(component.phoneDuplicate).toEqual(other);
      expect(component.form.valid).toBeTrue();

      component.submit();
      expect(customers.create).toHaveBeenCalledTimes(1);
    }));

    it('does not warn about the customer being edited', fakeAsync(() => {
      component.isEdit = true;
      component.customerId = 7;
      customers.getAll.and.returnValue(of(page([customer(7)])));

      component.form.patchValue(valid);
      tick(400);

      expect(component.phoneDuplicate).toBeNull();
    }));

    it('ignores customers whose phone only shares the last digits', fakeAsync(() => {
      customers.getAll.and.returnValue(of(page([customer(8, { phone: '03011234567' })])));

      component.form.patchValue(valid);
      tick(400);

      expect(component.phoneDuplicate).toBeNull();
    }));

    it('does not look anything up while the phone is invalid', fakeAsync(() => {
      component.form.patchValue({ ...valid, phone: 'abc' });
      tick(400);

      expect(customers.getAll).not.toHaveBeenCalled();
      expect(component.phoneDuplicate).toBeNull();
    }));

    it('clears the warning when the phone changes to one nobody has', fakeAsync(() => {
      customers.getAll.and.returnValue(of(page([customer(7)])));
      component.form.patchValue(valid);
      tick(400);
      expect(component.phoneDuplicate).not.toBeNull();

      customers.getAll.and.returnValue(of(page([])));
      component.form.patchValue({ phone: '03217654321' });
      tick(400);

      expect(component.phoneDuplicate).toBeNull();
    }));

    it('warns when another customer has the same e-mail, whatever the case', fakeAsync(() => {
      const other = customer(9, { email: 'Ahmed@Example.com' });
      customers.getAll.and.callFake((_page, _size, filter) =>
        of(page(filter?.search === 'ahmed@example.com' ? [other] : []))
      );

      component.form.patchValue({ ...valid, email: 'ahmed@example.com' });
      tick(400);

      expect(component.emailDuplicate).toEqual(other);
      expect(component.phoneDuplicate).toBeNull();
    }));

    it('shows no warning, and stays usable, when the lookup fails', fakeAsync(() => {
      customers.getAll.and.returnValue(throwError(() => new Error('offline')));

      component.form.patchValue(valid);
      tick(400);
      expect(component.phoneDuplicate).toBeNull();

      // The stream must survive the failure: the next change is looked up again.
      customers.getAll.and.returnValue(of(page([customer(7, { phone: '03217654321' })])));
      component.form.patchValue({ phone: '03217654321' });
      tick(400);
      expect(component.phoneDuplicate?.id).toBe(7);
    }));
  });
});
