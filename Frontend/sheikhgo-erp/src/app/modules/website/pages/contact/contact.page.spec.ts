import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { WebsiteLeadsService } from '../../core/leads.service';
import { ContactPage } from './contact.page';

describe('ContactPage form errors', () => {
  let fixture: ComponentFixture<ContactPage>;
  let host: HTMLElement;
  let contact: jasmine.Spy;

  const submit = () => {
    host.querySelector('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
  };
  const fill = (id: string, value: string) => {
    const field = host.querySelector<HTMLInputElement | HTMLTextAreaElement>(`#${id}`)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
  };
  const errorUnder = (id: string) => host.querySelector(`#${id}-error`)?.textContent?.trim() ?? null;

  beforeEach(() => {
    contact = jasmine.createSpy('contact').and.returnValue(of({ success: true }));
    TestBed.configureTestingModule({
      imports: [ContactPage],
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: WebsiteLeadsService, useValue: { contact } }],
    });
    fixture = TestBed.createComponent(ContactPage);
    fixture.detectChanges();
    host = fixture.nativeElement;
  });

  it('shows nothing before the visitor touches a field', () => {
    expect(host.querySelectorAll('.field-error').length).toBe(0);
    expect(host.querySelector('[aria-invalid]')).toBeNull();
  });

  it('marks every required field on an empty submit and focuses the first one', () => {
    submit();

    for (const id of ['firstName', 'lastName', 'company', 'email', 'message']) {
      const field = host.querySelector(`#${id}`)!;
      expect(errorUnder(id)).withContext(id).toBe('This field is required.');
      expect(field.getAttribute('aria-invalid')).withContext(id).toBe('true');
      expect(field.getAttribute('aria-describedby')).withContext(id).toBe(`${id}-error`);
    }
    expect(host.querySelector('.form-status.err')?.textContent?.trim()).toBe('Please fix the errors shown under the fields.');
    expect(document.activeElement).toBe(host.querySelector('#firstName'));
    expect(contact).not.toHaveBeenCalled();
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
    fill('message', 'Please call me back.');
    submit();

    expect(host.querySelectorAll('.field-error').length).toBe(0);
    expect(contact).toHaveBeenCalled();
  });

  it('opens the phone keypad for the phone field', () => {
    expect(host.querySelector('#phone')?.getAttribute('type')).toBe('tel');
  });
});
