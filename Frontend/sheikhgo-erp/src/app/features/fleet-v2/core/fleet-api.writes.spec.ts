import { TestBed } from '@angular/core/testing';
import { defer, firstValueFrom, of } from 'rxjs';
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
import { FleetApi, vehicleFields } from './fleet-api.service';
import { FleetLiveService } from './fleet-live.service';
import { CreateVehicleData } from './models';
import { TenantService } from './tenant.service';
import { ToastService } from './toast.service';

/** The form fields the old vehicle form had, all filled. */
const FULL: CreateVehicleData = {
  registrationNo: ' LEB-8825 ', vehicleCode: 'V-12', vin: 'JTDBR32E720123456', make: 'Toyota', model: 'Corolla', year: 2021, color: 'White',
  vehicleType: 'Car', fuelType: 'Diesel', seats: 5, branchId: 2, fleetGroupId: 4,
  fuelAverage: 12.5, currentMileage: 45_000, chassisNo: 'CH-998', engineNo: 'EN-771', purchaseDate: '2024-03-01', purchasePrice: 3_500_000,
  purchaseCurrencyCode: 'PKR', insuranceExpiryDate: '2027-02-28',
};

describe('FleetApi writes (what replaced the old vehicle and driver forms)', () => {
  let api: FleetApi;
  let vehicles: jasmine.SpyObj<VehicleService>;
  let drivers: jasmine.SpyObj<DriverService>;
  let gps: jasmine.SpyObj<GpsTrackingService>;
  const ctx = { canMutate: true };

  beforeEach(() => {
    vehicles = jasmine.createSpyObj<VehicleService>('VehicleService', ['create', 'createDraft', 'update', 'getById', 'getGps', 'assignGps', 'uploadDocument', 'setPrimaryVehicleImage', 'addDocument', 'getDocuments']);
    drivers = jasmine.createSpyObj<DriverService>('DriverService', ['create', 'update', 'getById', 'uploadPhoto']);
    gps = jasmine.createSpyObj<GpsTrackingService>('GpsTrackingService', ['registerTracker', 'getDevices']);
    vehicles.addDocument.and.returnValue(of(1));
    vehicles.getGps.and.returnValue(of({ gpsDeviceId: null }) as never);
    ctx.canMutate = true;
    TestBed.configureTestingModule({
      providers: [
        FleetApi,
        { provide: VehicleService, useValue: vehicles },
        { provide: DriverService, useValue: drivers },
        { provide: GpsTrackingService, useValue: gps },
        { provide: TenantContextService, useValue: ctx },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['show', 'error']) },
        ...[FleetAssignmentService, PlatformService, SmartAlertService, GlobalSearchService, AuditLogService, MaintenanceService, LookupService,
          FleetService, AuthService, TenantConfigService, TenantTimeService, TenantService, FleetLiveService].map((s) => ({ provide: s, useValue: {} })),
      ],
    });
    api = TestBed.inject(FleetApi);
  });

  it('maps every form field into the vehicle request, instead of fuel average 0 and odometer 0', () => {
    const f = vehicleFields(FULL);
    expect(f).toEqual(jasmine.objectContaining({
      registrationNumber: 'LEB-8825', fuelAverage: 12.5, currentMileage: 45_000, chassisNo: 'CH-998', engineNo: 'EN-771',
      purchaseDate: '2024-03-01T00:00:00Z', purchasePrice: 3_500_000, purchaseCurrencyCode: 'PKR', insuranceExpiryDate: '2027-02-28T00:00:00Z',
      branchId: 2, departmentId: 4, seatingCapacity: 5, fuelType: 2,
    }));
  });

  it('sends no price without its currency', () => {
    const f = vehicleFields({ registrationNo: 'X', purchasePrice: 900_000, purchaseCurrencyCode: null });
    expect(f.purchasePrice).toBeNull();
    expect(f.purchaseCurrencyCode).toBeNull();
  });

  it('creates the vehicle and registers the typed IMEI as its tracker', async () => {
    vehicles.create.and.returnValue(of(42));
    gps.registerTracker.and.returnValue(of({ id: 7 }) as never);
    vehicles.assignGps.and.returnValue(of(true));

    const id = await firstValueFrom(api.createVehicle({ ...FULL, imei: '356000000000001', sim: '03001234567', deviceModel: 'Concox GT06N' }));

    expect(id).toBe(42);
    expect(vehicles.create.calls.mostRecent().args[0].vehicle).toEqual(jasmine.objectContaining({ name: 'Toyota Corolla', fuelAverage: 12.5, currentMileage: 45_000 }));
    expect(gps.registerTracker).toHaveBeenCalledWith(jasmine.objectContaining({
      name: 'LEB-8825', uniqueId: '356000000000001', trackerModelKey: 'concox_gt06n', vendor: 'Concox', phone: '03001234567', vehicleId: 42, category: 'car',
    }));
    expect(vehicles.assignGps).toHaveBeenCalledWith(42, { gpsDeviceId: 7 });
    expect(vehicles.addDocument).not.toHaveBeenCalled();
  });

  it('names the vehicle and its new tracker as typed, and saves the registration, road tax and fitness expiry dates', async () => {
    vehicles.create.and.returnValue(of(44));
    gps.registerTracker.and.returnValue(of(9) as never);
    vehicles.assignGps.and.returnValue(of(true));

    await firstValueFrom(api.createVehicle({
      ...FULL, name: ' Coaster 1 ', imei: '356000000000004', deviceName: 'Coaster tracker',
      registrationExpiryDate: '2027-05-31', roadTaxExpiryDate: '2027-06-30', fitnessExpiryDate: null,
    }));

    expect(vehicles.create.calls.mostRecent().args[0].vehicle.name).toBe('Coaster 1');
    expect(gps.registerTracker.calls.mostRecent().args[0].name).toBe('Coaster tracker');
    expect(vehicles.addDocument.calls.allArgs()).toEqual([
      [44, { documentType: 'Registration', expiryDate: '2027-05-31T00:00:00Z' }],
      [44, { documentType: 'RoadTax', expiryDate: '2027-06-30T00:00:00Z' }],
    ]);
  });

  it('links a tracker chosen from GPS → Devices instead of registering one', async () => {
    vehicles.create.and.returnValue(of(45));
    vehicles.assignGps.and.returnValue(of(true));

    await firstValueFrom(api.createVehicle({ ...FULL, existingDeviceId: 12, imei: '356000000000005' }));

    expect(vehicles.assignGps).toHaveBeenCalledWith(45, { gpsDeviceId: 12 });
    expect(gps.registerTracker).not.toHaveBeenCalled();
  });

  it('offers only active trackers that are on no vehicle', async () => {
    gps.getDevices.and.returnValue(of([
      { id: 1, name: 'FMB920', uniqueId: '111', isActive: true },
      { id: 2, name: 'GT06N', uniqueId: '222', isActive: true, vehicleId: 9 },
      { id: 3, name: 'Old', uniqueId: '333', isActive: false },
    ]) as never);

    expect(await firstValueFrom(api.freeTrackers())).toEqual([{ id: 1, label: 'FMB920 · 111' }]);
  });

  it('opens the edit form with the name and the expiry dates stored on the documents', async () => {
    vehicles.getById.and.returnValue(of({ id: 42, name: 'Coaster 1', registrationNumber: 'LEB-8825', status: 1, gpsDeviceId: null }) as never);
    vehicles.getDocuments.and.returnValue(of([
      { id: 1, vehicleId: 42, documentType: 'Registration', fileUrl: '/r.pdf', expiryDate: '2027-05-31T00:00:00' },
      { id: 2, vehicleId: 42, documentType: 'Fitness', fileUrl: null, expiryDate: '2026-12-15T00:00:00' },
    ]) as never);

    const f = await firstValueFrom(api.vehicleForm(42));

    expect(f).toEqual(jasmine.objectContaining({ name: 'Coaster 1', registrationExpiryDate: '2027-05-31', roadTaxExpiryDate: null, fitnessExpiryDate: '2026-12-15' }));
  });

  it('saves a vehicle without a tracker as a draft, with the form\'s fields and dates', async () => {
    vehicles.createDraft.and.returnValue(of(43));

    await firstValueFrom(api.createVehicle({ ...FULL, registrationExpiryDate: '2027-05-31' }));

    expect(vehicles.create).not.toHaveBeenCalled();
    expect(vehicles.createDraft).toHaveBeenCalledWith(jasmine.objectContaining({ fuelAverage: 12.5, currentMileage: 45_000 }));
    expect(gps.registerTracker).not.toHaveBeenCalled();
    expect(vehicles.addDocument).toHaveBeenCalledWith(43, { documentType: 'Registration', expiryDate: '2027-05-31T00:00:00Z' });
  });

  it('saves the edited status and values, and links a tracker only when the vehicle has none', async () => {
    vehicles.getById.and.returnValue(of({ id: 42, name: 'Toyota Corolla', status: 1, gpsDeviceId: null }) as never);
    vehicles.update.and.returnValue(of(true));
    gps.registerTracker.and.returnValue(of(8) as never);
    vehicles.assignGps.and.returnValue(of(true));

    await firstValueFrom(api.updateVehicle(42, { ...FULL, status: 3, imei: '356000000000002' }));

    const sent = vehicles.update.calls.mostRecent().args[0];
    expect(sent.vehicle).toEqual(jasmine.objectContaining({ name: 'Toyota Corolla', status: 3, fuelAverage: 12.5, insuranceExpiryDate: '2027-02-28T00:00:00Z' }));
    expect(vehicles.assignGps).toHaveBeenCalledWith(42, { gpsDeviceId: 8 });

    gps.registerTracker.calls.reset();
    vehicles.getById.and.returnValue(of({ id: 42, name: 'Toyota Corolla', status: 1, gpsDeviceId: 5 }) as never);
    await firstValueFrom(api.updateVehicle(42, { ...FULL, imei: '356000000000003' }));
    expect(gps.registerTracker).not.toHaveBeenCalled();
  });

  it('uploads a photo as VehicleImage and makes it the main picture', async () => {
    vehicles.uploadDocument.and.returnValue(of({ documentId: 31, fileUrl: '/x.jpg', documentType: 'VehicleImage' }));
    vehicles.setPrimaryVehicleImage.and.returnValue(of(true));

    await firstValueFrom(api.uploadVehiclePhoto(42, new File(['x'], 'front.jpg', { type: 'image/jpeg' })));

    expect(vehicles.uploadDocument.calls.mostRecent().args[2]).toBe('VehicleImage');
    expect(vehicles.setPrimaryVehicleImage).toHaveBeenCalledWith(42, 31);
  });

  it('creates a driver with the CNIC, branch and department picked', async () => {
    drivers.create.and.returnValue(of(9));

    await firstValueFrom(api.createDriver('Ali Raza', { cnic: ' 35202-1234567-1 ', branchId: 2, departmentId: 4 }));

    expect(drivers.create.calls.mostRecent().args[0].driver).toEqual(jasmine.objectContaining({
      firstName: 'Ali', lastName: 'Raza', cnic: '35202-1234567-1', branchId: 2, departmentId: 4,
    }));
  });

  it('sends the email and date of birth the API requires, and the rest of the old personal step', async () => {
    drivers.create.and.returnValue(of(10));

    await firstValueFrom(api.createDriver('Usman Tariq Khan', {
      phone: '03001234567', email: ' usman@example.com ', dateOfBirth: '1990-04-02', gender: 'Male', nationality: 'Pakistan',
      emergencyContactName: ' Tariq Khan ', emergencyContact: '03007654321', licenseNo: 'LHR-D-1', licenseExpiresOn: '2029-01-31',
    }));

    expect(drivers.create.calls.mostRecent().args[0].driver).toEqual(jasmine.objectContaining({
      firstName: 'Usman', lastName: 'Tariq Khan', email: 'usman@example.com', dateOfBirth: '1990-04-02T00:00:00Z', gender: 'Male', nationality: 'Pakistan',
      emergencyContactName: 'Tariq Khan', emergencyContact: '03007654321', licenseNumber: 'LHR-D-1', licenseExpiryDate: '2029-01-31T00:00:00Z',
    }));
  });

  it('saves a profile edit: a changed name is split again, status and account are set, and a cleared branch is cleared', async () => {
    drivers.getById.and.returnValue(of({
      id: 9, fullName: 'Muhammad Ali Raza', firstName: 'Muhammad Ali', lastName: 'Raza', branchId: 2, status: 1, isActive: true, email: 'a@b.pk',
      licenseExpiryDate: '2028-08-01T00:00:00', dateOfBirth: '1990-04-02T00:00:00',
    }) as never);
    drivers.update.and.returnValue(of(true));

    await firstValueFrom(api.updateDriverProfile(9, { fullName: 'Muhammad Ali Raza', status: 4, isActive: false, branchId: null }));
    let sent = drivers.update.calls.mostRecent().args[0].driver;
    expect(sent).toEqual(jasmine.objectContaining({ firstName: 'Muhammad Ali', lastName: 'Raza', status: 4, isActive: false, branchId: null, email: 'a@b.pk' }));
    // stored days go back unchanged (as UTC midnight), not a day earlier
    expect(sent).toEqual(jasmine.objectContaining({ licenseExpiryDate: '2028-08-01T00:00:00Z', dateOfBirth: '1990-04-02T00:00:00Z' }));

    await firstValueFrom(api.updateDriverProfile(9, { fullName: 'Ali Raza Khan' }));
    sent = drivers.update.calls.mostRecent().args[0].driver;
    expect(sent).toEqual(jasmine.objectContaining({ firstName: 'Ali', lastName: 'Raza Khan', status: 1, isActive: true, branchId: 2 }));
  });

  it('keeps the stored CNIC on a profile edit unless one is typed, and clears it when emptied', async () => {
    drivers.getById.and.returnValue(of({ id: 9, fullName: 'Ali Raza', cnic: '11111-1111111-1', departmentId: 3, status: 1 }) as never);
    drivers.update.and.returnValue(of(true));

    await firstValueFrom(api.updateDriverProfile(9, { phone: '03001112223' }));
    expect(drivers.update.calls.mostRecent().args[0].driver).toEqual(jasmine.objectContaining({ cnic: '11111-1111111-1', departmentId: 3 }));

    await firstValueFrom(api.updateDriverProfile(9, { cnic: '' }));
    expect(drivers.update.calls.mostRecent().args[0].driver.cnic).toBeNull();
  });

  it('sends nothing while All companies is selected', async () => {
    ctx.canMutate = false;
    let sent = false;
    vehicles.create.and.returnValue(defer(() => { sent = true; return of(1); }));
    vehicles.createDraft.and.returnValue(defer(() => { sent = true; return of(1); }));

    await expectAsync(firstValueFrom(api.createVehicle(FULL))).toBeRejected();

    expect(sent).toBeFalse();
  });
});
