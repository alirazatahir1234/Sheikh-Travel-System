import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { WebsiteSelectMenuComponent, WebsiteSelectOption } from './website-select-menu.component';

describe('WebsiteSelectMenuComponent', () => {
  const options: WebsiteSelectOption[] = [
    { value: 'intl', short: 'USD', label: 'International (USD)' },
    { value: 'aed', short: 'AED', label: 'UAE (AED display)' },
    { value: 'pk', short: 'PKR', label: 'Pakistan (PKR)' },
  ];
  let fixture: ComponentFixture<WebsiteSelectMenuComponent>;
  let el: HTMLElement;
  let picked: string[];

  beforeEach(() => {
    fixture = TestBed.createComponent(WebsiteSelectMenuComponent);
    fixture.componentRef.setInput('options', options);
    fixture.componentRef.setInput('value', 'intl');
    fixture.componentRef.setInput('ariaLabel', 'Display currency');
    picked = [];
    fixture.componentInstance.valueChange.subscribe(v => picked.push(v));
    fixture.detectChanges();
    el = fixture.nativeElement;
  });

  const trigger = () => el.querySelector<HTMLButtonElement>('.trigger')!;
  const items = () => Array.from(el.querySelectorAll<HTMLElement>('[role="option"]'));

  it('shows only the current code while closed', () => {
    expect(trigger().textContent).toContain('USD');
    expect(trigger().getAttribute('aria-expanded')).toBe('false');
    expect(items().length).toBe(0);
  });

  it('opens a list of full names with the current one marked', () => {
    trigger().click();
    fixture.detectChanges();
    expect(items().map(i => i.textContent)).toEqual(
      jasmine.arrayContaining([jasmine.stringContaining('Pakistan (PKR)')]));
    expect(items()[0].getAttribute('aria-selected')).toBe('true');
  });

  it('emits the choice and closes', () => {
    trigger().click();
    fixture.detectChanges();
    items()[2].click();
    fixture.detectChanges();
    expect(picked).toEqual(['pk']);
    expect(items().length).toBe(0);
  });

  it('does not emit when the current value is chosen again', () => {
    trigger().click();
    fixture.detectChanges();
    items()[0].click();
    expect(picked).toEqual([]);
  });

  it('closes on an outside click and on Escape', () => {
    trigger().click();
    fixture.detectChanges();
    document.body.click();
    fixture.detectChanges();
    expect(items().length).toBe(0);

    trigger().click();
    fixture.detectChanges();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    expect(items().length).toBe(0);
  });

  it('moves with the arrow keys and picks with Enter', fakeAsync(() => {
    trigger().dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown' }));
    fixture.detectChanges();
    tick();
    expect(document.activeElement).toBe(items()[0]);

    const list = el.querySelector('[role="listbox"]')!;
    list.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
    expect(document.activeElement).toBe(items()[1]);
    list.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    fixture.detectChanges();
    expect(picked).toEqual(['aed']);
  }));
});
