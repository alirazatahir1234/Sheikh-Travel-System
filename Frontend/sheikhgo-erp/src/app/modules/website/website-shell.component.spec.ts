import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { WebsiteShellComponent } from './website-shell.component';

const FOCUSABLE = 'a[href], button:not([disabled]), input, select, textarea, [tabindex]:not([tabindex="-1"])';

describe('WebsiteShellComponent skip link', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [WebsiteShellComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
  });

  it('is the first focusable element on the page', () => {
    const fixture = TestBed.createComponent(WebsiteShellComponent);
    fixture.detectChanges();

    const first = (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>(FOCUSABLE);

    expect(first?.classList).toContain('skip-link');
    expect(first?.textContent?.trim()).toBe('Skip to main content');
  });

  it('moves focus to the main content without changing the URL', () => {
    const fixture = TestBed.createComponent(WebsiteShellComponent);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    const urlBefore = location.href;

    host.querySelector<HTMLElement>('.skip-link')!.click();

    expect(document.activeElement).toBe(host.querySelector('main'));
    expect(location.href).toBe(urlBefore);
  });
});
