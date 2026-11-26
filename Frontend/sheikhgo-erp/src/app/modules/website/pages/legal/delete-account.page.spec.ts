import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DeleteAccountPage } from './delete-account.page';

describe('DeleteAccountPage form errors', () => {
  let fixture: ComponentFixture<DeleteAccountPage>;
  let host: HTMLElement;

  const field = (id: string) => host.querySelector<HTMLInputElement>(`[formcontrolname="${id}"]`)!;
  const leave = (id: string, value?: string) => {
    if (value !== undefined) {
      field(id).value = value;
      field(id).dispatchEvent(new Event('input'));
    }
    field(id).dispatchEvent(new Event('blur'));
    fixture.detectChanges();
  };
  const errorUnder = (id: string) => host.querySelector(`#${id}-error`)?.textContent?.trim() ?? null;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [DeleteAccountPage], providers: [provideRouter([])] });
    fixture = TestBed.createComponent(DeleteAccountPage);
    fixture.detectChanges();
    host = fixture.nativeElement;
  });

  it('explains each field as the visitor leaves it (submit stays disabled until valid)', () => {
    leave('fullName');
    expect(errorUnder('fullName')).toBe('This field is required.');
    expect(field('fullName').getAttribute('aria-invalid')).toBe('true');

    leave('fullName', 'A');
    expect(errorUnder('fullName')).toBe('Enter at least 2 characters.');

    leave('email', 'not-an-email');
    expect(errorUnder('email')).toBe('Enter a valid email address.');

    leave('confirm');
    expect(errorUnder('confirm')).toBe('Tick this box to continue.');
    expect(field('confirm').getAttribute('aria-describedby')).toBe('confirm-error');

    expect(host.querySelector<HTMLButtonElement>('button[type="submit"]')!.disabled).toBeTrue();
  });

  it('clears a field error once the value is valid', () => {
    leave('fullName');
    leave('fullName', 'Test User');

    expect(errorUnder('fullName')).toBeNull();
    expect(field('fullName').getAttribute('aria-invalid')).toBeNull();
  });

  it('opens the phone keypad for the phone field', () => {
    expect(field('phone').getAttribute('type')).toBe('tel');
  });
});
