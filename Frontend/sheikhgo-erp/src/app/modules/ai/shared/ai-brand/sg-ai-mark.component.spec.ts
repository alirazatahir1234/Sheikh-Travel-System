import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SgAiMarkComponent } from './sg-ai-mark.component';

describe('SgAiMarkComponent', () => {
  let fixture: ComponentFixture<SgAiMarkComponent>;
  const el = (): HTMLElement => fixture.nativeElement as HTMLElement;
  const svg = (): SVGElement => el().querySelector('svg') as SVGElement;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [SgAiMarkComponent] }).compileComponents();
    fixture = TestBed.createComponent(SgAiMarkComponent);
  });

  it('shows the spark when ready and is hidden from assistive tech by default', () => {
    fixture.detectChanges();

    expect(el().querySelector('[data-part="spark"]')).not.toBeNull();
    expect(el().querySelectorAll('.dot').length).toBe(0);
    expect(svg().getAttribute('aria-hidden')).toBe('true');
    expect(svg().getAttribute('role')).toBeNull();
  });

  it('swaps the spark for three dots while thinking', () => {
    fixture.componentRef.setInput('state', 'thinking');
    fixture.detectChanges();

    expect(el().querySelectorAll('.dot').length).toBe(3);
    expect(el().querySelector('[data-part="spark"]')).toBeNull();
  });

  it('signals attention with shape and colour, not colour alone', () => {
    fixture.componentRef.setInput('state', 'attention');
    fixture.detectChanges();

    expect(el().querySelector('[data-part="alert"]')).not.toBeNull();
    expect(el().querySelector('[data-part="bubble"]')?.getAttribute('fill')).toBe('#B26A00');
  });

  it('becomes a named image when a label is given', () => {
    fixture.componentRef.setInput('label', 'SheikhGo AI');
    fixture.componentRef.setInput('size', 56);
    fixture.detectChanges();

    expect(svg().getAttribute('role')).toBe('img');
    expect(svg().getAttribute('aria-label')).toBe('SheikhGo AI');
    expect(svg().getAttribute('aria-hidden')).toBeNull();
    expect(svg().getAttribute('width')).toBe('56');
  });
});
