import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { WebsiteLeadsService } from '../../core/leads.service';
import { RequestDemoPage } from './request-demo.page';

describe('RequestDemoPage form errors', () => {
  let fixture: ComponentFixture<RequestDemoPage>;
  let host: HTMLElement;
  let requestDemo: jasmine.Spy;

  const submit = () => {
    host.querySelector('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
  };
  const fill = (id: string, value: string) => {
    const field = host.querySelector<HTMLInputElement>(`#${id}`)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
  };
  const errorUnder = (id: string) => host.querySelector(`#${id}-error`)?.textContent?.trim() ?? null;

  beforeEach(() => {
    requestDemo = jasmine.createSpy('requestDemo').and.returnValue(of({ success: true }));
    TestBed.configureTestingModule({
      imports: [RequestDemoPage],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: WebsiteLeadsService, useValue: { requestDemo } },
      ],
    });
    fixture = TestBed.createComponent(RequestDemoPage);
    fixture.detectChanges();
    host = fixture.nativeElement;
  });

  it('marks every required field on an empty submit and focuses the first one', () => {
    submit();

    for (const id of ['firstName', 'lastName', 'company', 'email']) {
      const field = host.querySelector(`#${id}`)!;
      expect(errorUnder(id)).withContext(id).toBe('This field is required.');
      expect(field.getAttribute('aria-invalid')).withContext(id).toBe('true');
      expect(field.getAttribute('aria-describedby')).withContext(id).toBe(`${id}-error`);
    }
    expect(host.querySelector('.form-status.err')?.textContent?.trim()).toBe('Please fix the errors shown under the fields.');
    expect(document.activeElement).toBe(host.querySelector('#firstName'));
    expect(requestDemo).not.toHaveBeenCalled();
  });

  it('explains a malformed email', () => {
    fill('email', 'not-an-email');
    submit();

    expect(errorUnder('email')).toBe('Enter a valid email address.');
  });

  it('sends a valid form with no errors', () => {
    fill('firstName', 'Test');
    fill('lastName', 'User');
    fill('company', 'Example Fleet');
    fill('email', 'test@example.com');
    submit();

    expect(host.querySelectorAll('.field-error').length).toBe(0);
    expect(requestDemo).toHaveBeenCalled();
  });

  it('opens the phone keypad for the phone field', () => {
    expect(host.querySelector('#phone')?.getAttribute('type')).toBe('tel');
  });
});
