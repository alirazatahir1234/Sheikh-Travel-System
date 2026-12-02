import { ComponentFixture, TestBed } from '@angular/core/testing';
import { CommonModule } from '@angular/common';
import { MatIconModule } from '@angular/material/icon';
import { StatTileComponent } from './stat-tile.component';

describe('StatTileComponent trend', () => {
  let fixture: ComponentFixture<StatTileComponent>;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [CommonModule, MatIconModule],
      declarations: [StatTileComponent]
    });
    fixture = TestBed.createComponent(StatTileComponent);
  });

  function render(trendUp: boolean | undefined, trendIcon?: string): HTMLElement {
    fixture.componentInstance.trend = 'Idle';
    fixture.componentInstance.trendUp = trendUp;
    fixture.componentInstance.trendIcon = trendIcon;
    fixture.detectChanges();
    return fixture.nativeElement.querySelector('.st-trend') as HTMLElement;
  }

  it('is neutral (no red, no arrow) when trendUp is unset', () => {
    const el = render(undefined);
    expect(el.classList).not.toContain('is-down');
    expect(el.classList).not.toContain('is-up');
    expect(el.querySelector('mat-icon')!.textContent!.trim()).toBe('remove');
  });

  it('is red with a down arrow only when trendUp is false', () => {
    const el = render(false);
    expect(el.classList).toContain('is-down');
    expect(el.querySelector('mat-icon')!.textContent!.trim()).toBe('arrow_downward');
  });

  it('shows the override icon in the good colour for an all-clear state', () => {
    const el = render(true, 'check');
    expect(el.classList).toContain('is-up');
    expect(el.querySelector('mat-icon')!.textContent!.trim()).toBe('check');
  });
});
