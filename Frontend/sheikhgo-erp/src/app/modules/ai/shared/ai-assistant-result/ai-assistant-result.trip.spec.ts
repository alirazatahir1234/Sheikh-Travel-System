import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Chart } from 'chart.js';
import { AiAssistantResultComponent } from './ai-assistant-result.component';

/** Real GetTripSummary reply ("Show trips of BWY 217 this week") that froze the tab on 2026-11-30. */
const TRIP_SUMMARY = {"responseType":"trip_booking_analytics","period":{"start":"2026-11-23T00:00:00Z","end":"2026-12-01T00:00:00Z"},"comparisonPeriod":{"start":"2026-11-15T00:00:00Z","end":"2026-11-23T00:00:00Z"},"kpis":[{"key":"totalTrips","label":"Total Trips","value":0,"unit":"count","icon":"route","tone":"teal","deltaPercent":null,"deltaLabel":"vs prior period"},{"key":"totalBookings","label":"Total Bookings","value":0,"unit":"count","icon":"event","tone":"blue","deltaPercent":null,"deltaLabel":"vs prior period"},{"key":"pendingBookings","label":"Pending Bookings","value":0,"unit":"count","icon":"schedule","tone":"orange","sharePercent":0,"deltaLabel":"no bookings"},{"key":"tripCompletionRate","label":"Trip Completion Rate","value":0,"unit":"percent","icon":"donut_large","tone":"purple","deltaPercent":0,"deltaLabel":"vs prior period"}],"statusDistribution":[{"key":"completed","label":"Completed","count":0},{"key":"inProgress","label":"In Progress","count":0},{"key":"pending","label":"Pending","count":0},{"key":"cancelled","label":"Cancelled","count":0},{"key":"others","label":"Others","count":0}],"trends":[{"date":"2026-11-23T00:00:00","trips":0,"completed":0,"bookings":0},{"date":"2026-11-24T00:00:00","trips":0,"completed":0,"bookings":0},{"date":"2026-11-25T00:00:00","trips":0,"completed":0,"bookings":0},{"date":"2026-11-26T00:00:00","trips":0,"completed":0,"bookings":0},{"date":"2026-11-27T00:00:00","trips":0,"completed":0,"bookings":0},{"date":"2026-11-28T00:00:00","trips":0,"completed":0,"bookings":0},{"date":"2026-11-29T00:00:00","trips":0,"completed":0,"bookings":0},{"date":"2026-11-30T00:00:00","trips":0,"completed":0,"bookings":0}],"recentTrips":[],"insights":["No material changes vs the prior period for trips and bookings."],"followUps":["View booking details","Show revenue for this month","Compare with last month","Top performing vehicles","Show on live map"],"trips":{"byStatus":[],"total":0,"completed":0,"cancelled":0,"inProgress":0,"pending":0,"others":0,"completionRatePercent":0},"bookings":{"totalBookings":0,"completed":0,"cancelled":0,"pending":0,"active":0,"completionRatePercent":0}};

describe('AiAssistantResultComponent (trip summary freeze)', () => {
  function render() {
    TestBed.configureTestingModule({ imports: [AiAssistantResultComponent], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(AiAssistantResultComponent);
    fixture.componentRef.setInput('answer', 'BWY 217 ki is hafta koi bhi trips ya bookings nahi hain.');
    fixture.componentRef.setInput('toolUsed', 'GetTripSummary');
    fixture.componentRef.setInput('data', TRIP_SUMMARY);
    fixture.detectChanges();
    return fixture;
  }

  it('every object getter returns the same reference between reads', () => {
    const c = render().componentInstance as unknown as Record<string, unknown>;
    const proto = Object.getPrototypeOf(c);
    const unstable = Object.entries(Object.getOwnPropertyDescriptors(proto))
      .filter(([, d]) => typeof d.get === 'function')
      .map(([name]) => name)
      .filter(name => {
        const a = c[name];
        return a !== null && typeof a === 'object' && a !== c[name];
      });
    expect(unstable).toEqual([]);
  });

  it('does not rebuild charts when nothing changed', () => {
    const fixture = render();
    const destroy = spyOn(Chart.prototype, 'destroy').and.callThrough();
    for (let i = 0; i < 5; i++) fixture.detectChanges();
    expect(destroy).not.toHaveBeenCalled();
  });
});
