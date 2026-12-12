import { TestBed, fakeAsync, tick } from '@angular/core/testing';
import { signal } from '@angular/core';
import { NEVER, Subject, of } from 'rxjs';
import { DriverListItem, DriverStatus } from '../../../core/models/driver.model';
import { DriverScore } from '../../../core/models/gps-tracking.model';
import { AuditLogService } from '../../../core/services/audit-log.service';
import { AuthService } from '../../../core/services/auth.service';
import { DriverService } from '../../../core/services/driver.service';
import { FleetAssignmentService } from '../../../core/services/fleet-assignment.service';
import { GlobalSearchService } from '../../../core/services/global-search.service';
import { GpsTrackingService } from '../../../core/services/gps-tracking.service';
import { LookupService } from '../../../core/services/lookup.service';
import { MaintenanceService } from '../../../core/services/maintenance.service';
import { PlatformService } from '../../../core/services/platform.service';
import { SmartAlertService } from '../../../core/services/smart-alert.service';
import { TenantConfigService } from '../../../core/services/tenant-config.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { TenantTimeService } from '../../../core/services/tenant-time.service';
import { VehicleService } from '../../../core/services/vehicle.service';
import { FleetService } from '../../../modules/fleet-management/services/fleet.service';
import { adultBornBy, driverFormProblems } from '../drivers/drivers-layout.component';
import { vehicleFormProblems } from '../vehicles/vehicle-form-drawer.component';
import { FleetApi, SCORES_TIMEOUT_MS, apiDay, toFleetGeofence } from './fleet-api.service';
import { FleetLiveService } from './fleet-live.service';
import { DriverRoster } from './models';
import { TenantService } from './tenant.service';
import { ToastService } from './toast.service';

const driver: DriverListItem = {
  id: 7, fullName: 'Kashif Butt', phone: '+923201234333', licenseNumber: 'LHR-1', licenseExpiryDate: '2028-08-01', licenseExpired: false,
  licenseExpiringSoon: false, status: DriverStatus.Available, isActive: true, verificationStatus: 'Verified', createdAt: '2026-01-01T00:00:00Z',
};
const stats = { totalDrivers: 1, active: 1, onTrip: 0, offDuty: 0, available: 1, onLeave: 0, suspended: 0, licensesExpired: 0, pendingVerification: 0 };

describe('FleetApi (fleet-v2 QA round)', () => {
  let api: FleetApi;
  let gps: jasmine.SpyObj<GpsTrackingService>;
  let vehicles: jasmine.SpyObj<VehicleService>;
  let drivers: jasmine.SpyObj<DriverService>;
  let maint: jasmine.SpyObj<MaintenanceService>;
  let toast: jasmine.SpyObj<ToastService>;

  beforeEach(() => {
    gps = jasmine.createSpyObj('GpsTrackingService', ['getDriverScoreRanking', 'getAllVehicleLocations', 'getTrips', 'registerTracker', 'getDriverPerformanceDetail']);
    gps.getAllVehicleLocations.and.returnValue(of([]));
    gps.getTrips.and.returnValue(of({ items: [], totalCount: 0, page: 1, pageSize: 500 }) as never);
    gps.getDriverScoreRanking.and.returnValue(NEVER);
    vehicles = jasmine.createSpyObj('VehicleService', ['getAll', 'create', 'createDraft', 'getGps', 'assignGps']);
    vehicles.getAll.and.returnValue(of({ items: [], totalCount: 0 }) as never);
    vehicles.create.and.returnValue(of(41));
    vehicles.createDraft.and.returnValue(of(42));
    vehicles.getGps.and.returnValue(of({ gpsDeviceId: null }) as never);
    vehicles.assignGps.and.returnValue(of(true));
    drivers = jasmine.createSpyObj('DriverService', ['getAll', 'getStats', 'create']);
    drivers.getAll.and.returnValue(of({ items: [driver], totalCount: 1 }) as never);
    drivers.getStats.and.returnValue(of(stats) as never);
    drivers.create.and.returnValue(of(99));
    maint = jasmine.createSpyObj('MaintenanceService', ['createSchedule']);
    maint.createSchedule.and.returnValue(of(5));
    toast = jasmine.createSpyObj('ToastService', ['show', 'error']);
    const platform = jasmine.createSpyObj('PlatformService', ['getBranches', 'getDepartments']);
    platform.getBranches.and.returnValue(of([]));
    platform.getDepartments.and.returnValue(of([]));
    const assign = jasmine.createSpyObj('FleetAssignmentService', ['list']);
    assign.list.and.returnValue(of({ items: [], totalCount: 0 }));

    TestBed.configureTestingModule({
      providers: [
        FleetApi,
        { provide: GpsTrackingService, useValue: gps },
        { provide: VehicleService, useValue: vehicles },
        { provide: DriverService, useValue: drivers },
        { provide: MaintenanceService, useValue: maint },
        { provide: PlatformService, useValue: platform },
        { provide: FleetAssignmentService, useValue: assign },
        { provide: ToastService, useValue: toast },
        { provide: TenantService, useValue: { tenantId: () => 1, version: signal(0), scopeId: () => null, branchIds: () => [] } },
        { provide: TenantContextService, useValue: { canMutate: true, isAllCompanies: false, currentTenantId: 1 } },
        { provide: FleetLiveService, useValue: { remember: () => undefined, assignment$: new Subject() } },
        { provide: AuthService, useValue: { getCurrentUser: () => null, hasPermission: () => true } },
        { provide: SmartAlertService, useValue: {} },
        { provide: GlobalSearchService, useValue: {} },
        { provide: AuditLogService, useValue: {} },
        { provide: FleetService, useValue: {} },
        { provide: TenantConfigService, useValue: {} },
        { provide: TenantTimeService, useValue: {} },
        { provide: LookupService, useValue: {} },
      ],
    });
    api = TestBed.inject(FleetApi);
  });

  describe('safety scores never block a screen', () => {
    it('roster answers while the ranking hangs, then once more after the scores timeout', fakeAsync(() => {
      const seen: DriverRoster[] = [];
      api.roster({}).subscribe((r) => seen.push(r));
      expect(seen.length).withContext('first answer without scores').toBe(1);
      expect(seen[0].rows[0].name).toBe('Kashif Butt');
      tick(SCORES_TIMEOUT_MS);
      expect(seen.length).toBe(2);
    }));

    it('roster fills in the safety score when the ranking answers', fakeAsync(() => {
      const ranking = new Subject<DriverScore[]>();
      gps.getDriverScoreRanking.and.returnValue(ranking);
      const seen: DriverRoster[] = [];
      api.roster({}).subscribe((r) => seen.push(r));
      ranking.next([{ driverId: 7, score: 91, safetyScore: 88 } as DriverScore]);
      ranking.complete();
      expect(seen.length).toBe(2);
      expect(seen[1].rows[0].safetyScore).toBe(88);
      tick(SCORES_TIMEOUT_MS);
    }));

    it('a timed-out ranking is asked again by the next screen', fakeAsync(() => {
      api.roster({}).subscribe();
      tick(SCORES_TIMEOUT_MS);
      api.roster({}).subscribe();
      tick(SCORES_TIMEOUT_MS);
      expect(gps.getDriverScoreRanking).toHaveBeenCalledTimes(2);
    }));
  });

  describe('add vehicle', () => {
    it('saves a vehicle without an IMEI as a draft and links nothing', () => {
      let id = 0;
      api.createVehicle({ registrationNo: 'qa-1', fuelType: 'Diesel', serviceIntervalKm: null }).subscribe((x) => (id = x));
      expect(id).toBe(42);
      expect(vehicles.createDraft).toHaveBeenCalled();
      expect(vehicles.create).not.toHaveBeenCalled();
      expect(gps.registerTracker).not.toHaveBeenCalled();
    });

    it('registers and links the tracker, and saves the service interval as a mileage schedule', () => {
      gps.registerTracker.and.returnValue(of({ id: 300 }) as never);
      api.createVehicle({ registrationNo: 'leb-1', fuelType: 'Petrol', imei: '359632104569871', sim: '03001234567', deviceModel: 'Concox GT06N', serviceIntervalKm: 10000 }).subscribe();
      expect(vehicles.create).toHaveBeenCalled();
      expect(gps.registerTracker).toHaveBeenCalledWith(jasmine.objectContaining({ uniqueId: '359632104569871', phone: '03001234567', trackerModelKey: 'concox_gt06n', vehicleId: 41 }));
      expect(vehicles.assignGps).toHaveBeenCalledWith(41, { gpsDeviceId: 300 });
      expect(maint.createSchedule).toHaveBeenCalledWith(jasmine.objectContaining({ vehicleId: 41, intervalType: 'Mileage', intervalValue: 10000 }));
    });

    it('does not assign again when registering already linked the tracker', () => {
      gps.registerTracker.and.returnValue(of({ id: 300 }) as never);
      vehicles.getGps.and.returnValue(of({ gpsDeviceId: 300 }) as never);
      api.createVehicle({ registrationNo: 'leb-1', fuelType: 'Petrol', imei: '359632104569871' }).subscribe();
      expect(vehicles.assignGps).not.toHaveBeenCalled();
    });

    it('keeps the vehicle and says so when the tracker cannot be registered', () => {
      const failing = new Subject<never>();
      gps.registerTracker.and.returnValue(failing as never);
      let id = 0;
      api.createVehicle({ registrationNo: 'leb-1', fuelType: 'Petrol', imei: '359632104569871' }).subscribe((x) => (id = x));
      failing.error({ status: 409, error: { message: 'IMEI already registered' } });
      expect(id).toBe(41);
      expect(toast.error).toHaveBeenCalledWith(jasmine.stringContaining('tracker was not linked'));
    });
  });

  describe('add driver', () => {
    it('sends email, date of birth and department, with calendar days that cannot shift', () => {
      api.createDriver('Ali Raza', { phone: '03001234567', email: 'ali@example.com', dateOfBirth: '1990-04-12', departmentId: 3,
        licenseNo: 'LHR-D-1', licenseExpiresOn: '2028-06-15', hireDate: '2026-01-15' }).subscribe();
      const body = drivers.create.calls.mostRecent().args[0].driver;
      expect(body).toEqual(jasmine.objectContaining({ email: 'ali@example.com', departmentId: 3,
        dateOfBirth: '1990-04-12T00:00:00Z', licenseExpiryDate: '2028-06-15T00:00:00Z', hireDate: '2026-01-15T00:00:00Z' }));
    });

    it('apiDay pins bare dates and zone-less midnights to UTC midnight and leaves anything else', () => {
      expect(apiDay('2028-06-15')).toBe('2028-06-15T00:00:00Z');
      expect(apiDay('2028-06-15T00:00:00')).toBe('2028-06-15T00:00:00Z');
      expect(apiDay('2028-06-15T00:00:00.000')).toBe('2028-06-15T00:00:00Z');
      expect(apiDay('2028-06-14T19:00:00Z')).toBe('2028-06-14T19:00:00Z');
      expect(apiDay(null)).toBeNull();
    });
  });

  describe('form rules', () => {
    const today = '2026-11-30';

    it('driver form: the API’s required fields and the QA inputs', () => {
      const ok = { phone: '03001234567', email: 'a@b.pk', dateOfBirth: '1990-01-01', licenseNo: 'L-1', licenseExpiresOn: '2028-06-15' };
      expect(driverFormProblems('Ali', ok, today)).toEqual([]);
      expect(driverFormProblems('Ali', { ...ok, phone: 'abc-xyz' }, today).join()).toContain('Phone');
      expect(driverFormProblems('Ali', { ...ok, hireDate: '2031-01-01' }, today).join()).toContain('Hire date');
      expect(driverFormProblems('Ali', { ...ok, email: null }, today).join()).toContain('Email');
      expect(driverFormProblems('Ali', { ...ok, dateOfBirth: '2010-01-01' }, today).join()).toContain('18');
      expect(driverFormProblems('Ali', { ...ok, licenseExpiresOn: today }, today).join()).toContain('expired');
      expect(adultBornBy(today)).toBe('2008-11-30');
    });

    it('vehicle form: year 3050, seats -5 and a non-numeric IMEI are refused', () => {
      const ok = { registrationNo: 'QA-1', fuelType: 'Petrol' };
      expect(vehicleFormProblems(ok, { edit: false, maxYear: 2027 })).toEqual([]);
      expect(vehicleFormProblems({ ...ok, year: 3050 }, { edit: false, maxYear: 2027 }).join()).toContain('Year');
      expect(vehicleFormProblems({ ...ok, seats: -5 }, { edit: false, maxYear: 2027 }).join()).toContain('Seats');
      expect(vehicleFormProblems({ ...ok, imei: '35963x' }, { edit: false, maxYear: 2027 }).join()).toContain('IMEI');
      expect(vehicleFormProblems({ ...ok, fuelType: null }, { edit: false, maxYear: 2027 }).join()).toContain('fuel');
    });
  });
});

describe('fleet live map geofences', () => {
  const base = { id: 1, name: 'Zone', centerLat: 31.5, centerLng: 74.3, radiusMeters: 0, isActive: true };

  it('reads a route corridor as its centre line and width instead of dropping it', () => {
    const g = toFleetGeofence({
      ...base, name: 'GT Road', areaType: 'corridor', corridorWidthMeters: 250,
      geoJson: JSON.stringify({ type: 'Feature', properties: {}, geometry: { type: 'LineString', coordinates: [[74.3, 31.5], [74.4, 31.6]] } })
    });
    expect(g.kind).toBe('corridor');
    expect(g.line).toEqual([[31.5, 74.3], [31.6, 74.4]]);
    expect(g.widthM).toBe(250);
    expect(g.polygon).toBeNull();
  });

  it('still reads polygons (Feature or bare) and circles', () => {
    const ring = [[74.3, 31.5], [74.31, 31.5], [74.31, 31.51], [74.3, 31.5]];
    const feature = toFleetGeofence({ ...base, areaType: 'polygon', geoJson: JSON.stringify({ type: 'Feature', geometry: { type: 'Polygon', coordinates: [ring] } }) });
    expect(feature.kind).toBe('polygon');
    expect(feature.polygon).toEqual([[31.5, 74.3], [31.5, 74.31], [31.51, 74.31]]);
    expect(toFleetGeofence({ ...base, areaType: 'polygon', geoJson: JSON.stringify({ type: 'Polygon', coordinates: [ring] }) }).kind).toBe('polygon');
    expect(toFleetGeofence({ ...base, areaType: 'circle', radiusMeters: 300, geoJson: null }).kind).toBe('circle');
    expect(toFleetGeofence({ ...base, areaType: 'corridor', geoJson: 'broken' }).kind).toBe('unknown');
  });
});
