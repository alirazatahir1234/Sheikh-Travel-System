import { TestBed } from '@angular/core/testing';
import { firstValueFrom, of } from 'rxjs';
import { AuditLogService } from '../../../core/services/audit-log.service';
import { AuthService } from '../../../core/services/auth.service';
import { DriverService } from '../../../core/services/driver.service';
import { FleetAssignmentService } from '../../../core/services/fleet-assignment.service';
import { FleetAssignment } from '../../../core/models/fleet-assignment.model';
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
import { FleetApi } from './fleet-api.service';
import { FleetLiveService } from './fleet-live.service';
import { CreateAssignment } from './models';
import { TenantService } from './tenant.service';
import { ToastService } from './toast.service';

const BODY: CreateAssignment = {
  vehicleId: 7, driverId: 3, type: 'Temporary', startUtc: '2026-12-10T05:00:00.000Z', expectedReturnUtc: '2026-12-13T13:00:00.000Z',
  purpose: 'Sialkot route', odometerOutKm: 45_000, fuelOut: 'Full', requireHandoverPhotos: true, notifyDriverWhatsApp: true,
};

describe('FleetApi.createAssignment (approval flag)', () => {
  let api: FleetApi;
  let assignments: jasmine.SpyObj<FleetAssignmentService>;

  beforeEach(() => {
    assignments = jasmine.createSpyObj<FleetAssignmentService>('FleetAssignmentService', ['create', 'getById']);
    assignments.create.and.returnValue(of(42));
    assignments.getById.and.returnValue(of({ assignmentNo: 'ASN-000042' } as unknown as FleetAssignment));
    TestBed.configureTestingModule({
      providers: [
        FleetApi,
        { provide: FleetAssignmentService, useValue: assignments },
        { provide: TenantContextService, useValue: { canMutate: true } },
        { provide: FleetLiveService, useValue: { assignment$: { next: jasmine.createSpy('next') } } },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['show', 'error']) },
        ...[VehicleService, DriverService, GpsTrackingService, PlatformService, SmartAlertService, GlobalSearchService, AuditLogService,
          MaintenanceService, LookupService, FleetService, AuthService, TenantConfigService, TenantTimeService, TenantService].map((s) => ({ provide: s, useValue: {} })),
      ],
    });
    api = TestBed.inject(FleetApi);
  });

  it('"Create assignment" asks for no approval, so the row is stored Active (or Scheduled for a future start)', async () => {
    const r = await firstValueFrom(api.createAssignment({ ...BODY, saveAsDraft: false }));
    expect(r).toEqual(jasmine.objectContaining({ id: 42, number: 'ASN-000042' }));
    expect(assignments.create).toHaveBeenCalledWith(jasmine.objectContaining({
      vehicleId: 7, driverId: 3, assignmentType: 'Temporary', startDate: BODY.startUtc, requiresApproval: false,
    }));
  });

  it('"Save as draft" is the only path that asks for approval', async () => {
    await firstValueFrom(api.createAssignment({ ...BODY, saveAsDraft: true }));
    expect(assignments.create).toHaveBeenCalledWith(jasmine.objectContaining({ requiresApproval: true }));
  });

  it('omitting saveAsDraft means no approval', async () => {
    await firstValueFrom(api.createAssignment(BODY));
    expect(assignments.create).toHaveBeenCalledWith(jasmine.objectContaining({ requiresApproval: false }));
  });
});
