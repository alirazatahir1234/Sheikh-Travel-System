import { FleetAssignment } from '../../../core/models/fleet-assignment.model';
import { DriverListItem, DriverStatus } from '../../../core/models/driver.model';
import { VehicleLocation } from '../../../core/models/gps-tracking.model';
import { FuelType, VehicleListItem, VehicleStatus } from '../../../core/models/vehicle.model';
import * as B from './erp-bridge';

const now = Date.now();
const iso = (msFromNow: number) => new Date(now + msFromNow).toISOString();
const H = 3_600_000, D = 24 * H;

function vehicle(over: Partial<VehicleListItem> = {}): VehicleListItem {
  return {
    id: 1, name: 'Toyota Corolla', registrationNumber: 'LEB-8825', vehicleCode: 'ST-1', make: 'Toyota', model: 'Corolla', year: 2023,
    seatingCapacity: 4, fuelAverage: 12, fuelType: FuelType.Petrol, currentMileage: 18000, status: VehicleStatus.Available, branchId: 1,
    createdAt: iso(-100 * D), hasGpsDevice: true, gpsImei: '8622', ...over,
  };
}
function location(over: Partial<VehicleLocation> = {}): VehicleLocation {
  return { vehicleId: 1, vehicleName: 'Toyota Corolla', registrationNumber: 'LEB-8825', latitude: 32.25, longitude: 74.65, lastUpdated: iso(-60_000), speed: 0, status: 'parked', hasGps: true, ignition: false, ...over };
}
function assignment(over: Partial<FleetAssignment> = {}): FleetAssignment {
  return {
    id: 4, assignmentNo: 'ASN-001004', vehicleId: 1, vehicleName: 'Corolla', vehicleRegistration: 'LEB-8825', driverId: 1, driverName: 'Kashif Butt',
    assignmentType: 'Temporary', status: 'Active', displayStatus: 'Active', startAt: iso(-3 * D), endAt: null, createdAt: iso(-3 * D),
    gpsOnline: true, driverLicenseExpiringSoon: false, vehicleMaintenanceDue: false, ...over,
  };
}
function driver(over: Partial<DriverListItem> = {}): DriverListItem {
  return {
    id: 1, fullName: 'Kashif Butt', phone: '+923201234333', licenseNumber: 'LHR-1', licenseExpiryDate: '2028-08-01', licenseExpired: false,
    licenseExpiringSoon: false, status: DriverStatus.Available, isActive: true, verificationStatus: 'Verified', createdAt: iso(-300 * D), ...over,
  };
}

describe('fleet-v2 erp-bridge', () => {
  describe('vehicles', () => {
    it('maps ERP fleet statuses to the five design statuses', () => {
      expect(B.liveStatusOf('moving', true)).toBe('Moving');
      expect(B.liveStatusOf('parked', true)).toBe('Parked');
      expect(B.liveStatusOf('never_seen', true)).toBe('Offline');
      expect(B.liveStatusOf('moving', false)).toBe('NoGps');
    });

    it('treats a linked tracker without a fix as Offline (not No GPS) and flags it', () => {
      const v = B.toVehicleLive(vehicle(), location({ status: 'never_seen', hasGps: false, lastUpdated: '', latitude: 0, longitude: 0 }));
      expect(v.status).toBe('Offline');
      expect(v.flags.map((f) => f.code)).toContain('never_seen');
    });

    it('a vehicle with no tracker is No GPS with the no_tracker flag', () => {
      const v = B.toVehicleLive(vehicle({ hasGpsDevice: false, gpsImei: null }), location({ hasGps: false, status: 'offline' }));
      expect(v.status).toBe('NoGps');
      expect(v.flags.some((f) => f.code === 'no_tracker')).toBeTrue();
    });

    it('flags service due and engine-on-without-driver', () => {
      const v = B.toVehicleLive(vehicle({ serviceAlert: 'Service Due', driverName: null }), location({ status: 'idle', ignition: true }));
      const codes = v.flags.map((f) => f.code);
      expect(codes).toContain('service_due');
      expect(codes).toContain('engine_on_no_driver');
    });

    it('converts GSM dBm / CSQ / bars to 0–5 bars', () => {
      expect(B.gsmBars(-65)).toBe(5);
      expect(B.gsmBars(-95)).toBe(2);
      expect(B.gsmBars(31)).toBe(5);
      expect(B.gsmBars(3)).toBe(3);
      expect(B.gsmBars(null)).toBeNull();
    });

    it('re-classifies a hub position with the ERP rule', () => {
      const prev = B.toVehicleLive(vehicle(), location());
      const next = B.applyPosition(prev, { id: 1, vehicleId: 1, latitude: 32.3, longitude: 74.7, speed: 55, ignition: true, timestamp: new Date().toISOString() });
      expect(next.status).toBe('Moving');
      expect(next.lat).toBe(32.3);
      expect(next.statusSinceUtc).not.toBeNull();
    });

    it('shows the entered odometer, not the tracker counter', () => {
      const v = B.toVehicleLive(vehicle({ currentMileage: 77990 }), location({ totalDistanceKm: 12036 }));
      expect(v.odometerKm).toBe(77990);
      expect(v.trackerKm).toBe(12036);
    });

    it('falls back to the tracker counter when no odometer was entered', () => {
      expect(B.toVehicleLive(vehicle({ currentMileage: 0 }), location({ totalDistanceKm: 12036 })).odometerKm).toBe(12036);
      expect(B.toVehicleLive(vehicle({ currentMileage: 0 }), location()).odometerKm).toBe(0);
      expect(B.toVehicleLive(undefined, location({ totalDistanceKm: 500 })).odometerKm).toBe(500);
    });

    it('a live position moves the odometer by what the tracker counted', () => {
      const prev = B.toVehicleLive(vehicle({ currentMileage: 77990 }), location({ totalDistanceKm: 12036 }));
      const pos = (km?: number) => ({ id: 1, vehicleId: 1, latitude: 32.3, longitude: 74.7, speed: 40, timestamp: new Date().toISOString(), totalDistanceKm: km });
      const a = B.applyPosition(prev, pos(12050));
      expect(a.odometerKm).toBe(78004);
      expect(B.applyPosition(a, pos(undefined)).odometerKm).toBe(78004);
      const reset = B.applyPosition(a, pos(3));
      expect(reset.odometerKm).toBe(78004);
      expect(B.applyPosition(reset, pos(10)).odometerKm).toBe(78011);
      expect(B.applyPosition(a, pos(12050 + 5000)).odometerKm).toBe(78004);
    });
  });

  describe('assignments', () => {
    it('maps ERP statuses and detects overdue by return time', () => {
      expect(B.toBrief(assignment({ status: 'PendingApproval', displayStatus: 'PendingApproval' })).status).toBe('Draft');
      const late = B.toBrief(assignment({ endAt: iso(-2 * D) }));
      expect(late.status).toBe('Active');
      expect(late.isOverdue).toBeTrue();
      expect(B.toBrief(assignment({ status: 'Completed', displayStatus: 'Completed', endAt: iso(-D) })).returnedUtc).toBeTruthy();
    });

    it('draws an overdue assignment up to now and stacks overlapping ones in lanes', () => {
      const from = new Date(now - 2 * D), to = new Date(now + 12 * D);
      const overdue = B.toBrief(assignment({ id: 2, assignmentNo: 'ASN-1', startAt: iso(-40 * D), endAt: iso(-30 * D), displayStatus: 'Overdue', status: 'Overdue' }));
      const open = B.toBrief(assignment());
      const { bars, lanes } = B.barsFor([overdue, open], from, to, 'vehicles');
      expect(lanes).toBe(2);
      expect(bars.find((b) => b.assignmentId === 2)!.kind).toBe('over');
      expect(new Date(bars.find((b) => b.assignmentId === 2)!.endUtc!).getTime()).toBeGreaterThan(now - 60_000);
      expect(B.overlaps([overdue, open]).length).toBe(1);
    });

    it('turns validate issues into a readiness checklist and lists what will be completed', () => {
      const r = B.readinessFrom({
        canProceed: true,
        issues: [{ code: 'VehicleConflict', message: 'LEB-8825 already has ASN-001004. Continuing will complete that assignment and transfer the vehicle.', severity: 'Warning' }],
      }, {});
      expect(r.blocked).toBeFalse();
      expect(r.checks.find((c) => c.key === 'vehicle')!.state).toBe('Warning');
      expect(r.willClose).toEqual(['LEB-8825 already has ASN-001004.']);

      const blocked = B.readinessFrom({ canProceed: false, issues: [{ code: 'LicenseExpired', message: 'License expired', severity: 'Error' }] }, {});
      expect(blocked.blocked).toBeTrue();
      expect(blocked.checks.find((c) => c.key === 'license')!.state).toBe('Blocked');
    });
  });

  describe('drivers', () => {
    it('masks phone numbers on list rows (PII)', () => {
      expect(B.maskPhone('+923201234333')).toBe('•••• 4333');
      expect(B.toDriverRow(driver(), 90).phone).toBe('•••• 4333');
    });

    it('explains why a driver cannot be dispatched', () => {
      expect(B.blockReason(driver({ licenseExpired: true }))).toBe('License expired');
      expect(B.blockReason(driver({ verificationStatus: 'Pending' }))).toBe('Not verified');
      expect(B.blockReason(driver({ status: DriverStatus.OnLeave }))).toBe('On leave');
      expect(B.blockReason(driver())).toBeNull();
    });

    it('puts driver documents into the ERP slots, the medical certificate of the old driver form included', () => {
      const docs = B.driverDocuments([{ id: 1, documentType: 'DrivingLicense', fileUrl: '/l.pdf', expiryDate: null, status: 'Approved', createdAt: iso(-D) }]);
      expect(docs.map((d) => d.docType)).toEqual(['CNIC', 'DrivingLicense', 'BackgroundCheck', 'MedicalCertificate']);
      expect(docs[0].state).toBe('Missing');
      expect(docs[1].state).toBe('Valid');
    });

    it('offers the route permit slot as the Permit type the API accepts, and names road tax', () => {
      const docs = B.vehicleDocuments([{ id: 2, vehicleId: 1, documentType: 'RoadTax', fileUrl: null, expiryDate: '2027-06-30' }] as never, { insuranceExpiryDate: null });
      expect(docs.find((d) => d.label === 'Route permit')?.docType).toBe('Permit');
      expect(docs.find((d) => d.docType === 'RoadTax')?.label).toBe('Road tax');
    });
  });
});
