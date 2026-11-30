import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Chart } from 'chart.js';
import { AiAssistantResultComponent } from './ai-assistant-result.component';

/**
 * The assistant froze the tab on "How many vehicles are offline?". The chart data was a getter that
 * built a new object on every change detection; ui-chart rebuilds its Chart.js chart on every new
 * data reference, and each rebuilt chart's resize/animation frames ran change detection again.
 */
describe('AiAssistantResultComponent (assistant freeze)', () => {
  const fleetStatus = {
    responseType: 'fleet_status_analytics',
    summary: { total: 3, online: 2, offline: 1, moving: 1, idle: 0, parked: 1 },
  };

  function render() {
    TestBed.configureTestingModule({ imports: [AiAssistantResultComponent], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(AiAssistantResultComponent);
    fixture.componentRef.setInput('answer', '1 vehicle is offline.');
    fixture.componentRef.setInput('toolUsed', 'get_fleet_status');
    fixture.componentRef.setInput('data', fleetStatus);
    fixture.detectChanges();
    return fixture;
  }

  it('keeps the same chart data between change detections', () => {
    const fixture = render();
    const c = fixture.componentInstance;
    expect(c.statusChartData).not.toBeNull();
    expect(c.statusChartData).toBe(c.statusChartData);
    expect(c.fleetStatus).toBe(c.fleetStatus);
    expect(c.fleetHeroKpis).toBe(c.fleetHeroKpis);
  });

  it('does not rebuild the status chart when nothing changed', () => {
    const fixture = render();
    const destroy = spyOn(Chart.prototype, 'destroy').and.callThrough();
    for (let i = 0; i < 5; i++) fixture.detectChanges();
    expect(destroy).not.toHaveBeenCalled();
  });

  it('recomputes when a new reply arrives', () => {
    const fixture = render();
    const before = fixture.componentInstance.statusChartData;
    fixture.componentRef.setInput('data', { ...fleetStatus, summary: { ...fleetStatus.summary, offline: 2, online: 1 } });
    fixture.detectChanges();
    expect(fixture.componentInstance.statusChartData).not.toBe(before);
    expect(fixture.componentInstance.fleetStatus?.summary.offline).toBe(2);
  });
});
