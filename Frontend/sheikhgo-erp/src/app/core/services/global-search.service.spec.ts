import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { EntitlementStore } from '../subscription/entitlement.store';
import { BookingService } from './booking.service';
import { CustomerService } from './customer.service';
import { DriverService } from './driver.service';
import { FuelLogService } from './fuel-log.service';
import { GlobalSearchService } from './global-search.service';
import { MaintenanceService } from './maintenance.service';
import { PaymentService } from './payment.service';
import { RouteService } from './route.service';
import { VehicleService } from './vehicle.service';

describe('GlobalSearchService: only the lists of the modules the company has', () => {
  const services = {
    vehicles: VehicleService, drivers: DriverService, customers: CustomerService, bookings: BookingService,
    routes: RouteService, payments: PaymentService, fuel: FuelLogService, maintenance: MaintenanceService
  };

  /** The names of the lists that were asked for when a company with these modules searches. */
  function asked(modules: string[]): string[] {
    const calls: string[] = [];
    TestBed.configureTestingModule({
      providers: [
        { provide: EntitlementStore, useValue: { companyHasModule: (code: string) => modules.includes(code) } },
        ...Object.entries(services).map(([name, token]) => ({
          provide: token as unknown,
          useValue: { getAll: () => { calls.push(name); return of({ items: [] }); } }
        }))
      ]
    });
    TestBed.inject(GlobalSearchService).search('abc').subscribe();
    return calls;
  }

  it('asks for no fleet, booking or payment list for a TravelNexus or Cargo company', () => {
    expect(asked(['DASHBOARD', 'ACCESS', 'TRAVEL_AGENCY', 'CARGO_CLEARANCE'])).toEqual([]);
  });

  it('asks for every list for a GPS company, as before', () => {
    expect(asked(['DASHBOARD', 'GPS', 'FLEET']).sort()).toEqual(Object.keys(services).sort());
  });

  it('asks only for the modules bought without GPS', () => {
    expect(asked(['FLEET', 'RENTAL', 'FINANCE']).sort()).toEqual(['drivers', 'fuel', 'maintenance', 'payments', 'vehicles']);
  });
});
