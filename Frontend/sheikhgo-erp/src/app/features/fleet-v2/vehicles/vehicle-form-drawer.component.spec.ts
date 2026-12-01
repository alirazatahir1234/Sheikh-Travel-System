import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { CreateVehicleData, VehicleDetail } from '../core/models';
import { ToastService } from '../core/toast.service';
import { VehicleFormDrawerComponent } from './vehicle-form-drawer.component';

const STORED: CreateVehicleData = {
  registrationNo: 'LEB-8825', make: 'Toyota', model: 'Corolla', fuelType: 'Petrol', seats: 5, branchId: 1, fleetGroupId: 10,
  fuelAverage: 11, currentMileage: 50_000, chassisNo: 'CH-1', engineNo: 'EN-1', purchaseDate: '2024-03-01', purchasePrice: null,
  purchaseCurrencyCode: null, insuranceExpiryDate: '2027-01-31', status: 2, imei: '356000000000009', sim: null, deviceModel: 'Teltonika FMB920',
  trackerLinked: true,
};

describe('VehicleFormDrawerComponent (the fields the old vehicle form had)', () => {
  let api: jasmine.SpyObj<FleetApi>;

  beforeEach(() => {
    api = jasmine.createSpyObj<FleetApi>('FleetApi', ['formChoices', 'vehicleForm', 'createVehicle', 'updateVehicle', 'freeTrackers', 'vehicleTypes']);
    api.vehicleTypes.and.returnValue(of(['MOTOR CAR']));
    api.freeTrackers.and.returnValue(of([{ id: 12, label: 'FMB920 · 356000000000012' }]));
    api.formChoices.and.returnValue(of({
      branches: [{ id: 1, name: 'Pasrur' }, { id: 2, name: 'Sialkot' }],
      departments: [{ id: 10, name: 'Rental', branchId: 1 }, { id: 11, name: 'Transport', branchId: 2 }, { id: 12, name: 'Shared', branchId: null }],
      currencies: [{ code: 'PKR', name: 'Pakistani Rupee' }],
    }));
    TestBed.configureTestingModule({
      imports: [VehicleFormDrawerComponent],
      providers: [{ provide: FleetApi, useValue: api }, { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['show', 'error']) }],
    });
  });

  async function open(edit: Partial<VehicleDetail> | null) {
    const f = TestBed.createComponent(VehicleFormDrawerComponent);
    if (edit) f.componentRef.setInput('edit', edit as VehicleDetail);
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    return f;
  }

  it('edits the whole stored vehicle and saves it whole', async () => {
    api.vehicleForm.and.returnValue(of({ ...STORED }));
    api.updateVehicle.and.returnValue(of(undefined));
    const f = await open({ live: { id: 42, plate: 'LEB-8825' } } as Partial<VehicleDetail>);
    const c = f.componentInstance;

    expect(api.vehicleForm).toHaveBeenCalledWith(42);
    expect(c.m).toEqual(STORED);
    expect(c.statuses().map((s) => s.label)).toEqual(['Available', 'Maintenance', 'Retired', 'On trip']);

    c.m.fuelAverage = 12.5;
    c.save();

    expect(api.updateVehicle).toHaveBeenCalledWith(42, jasmine.objectContaining({
      fuelAverage: 12.5, currentMileage: 50_000, chassisNo: 'CH-1', insuranceExpiryDate: '2027-01-31', status: 2, fleetGroupId: 10,
    }));
  });

  it('offers the departments of the chosen branch, and those of no branch', async () => {
    const f = await open(null);
    expect(f.componentInstance.departmentsFor(1).map((d) => d.name)).toEqual(['Rental', 'Shared']);
    expect(f.componentInstance.departmentsFor(null).length).toBe(3);
  });

  it('offers the free trackers on a new vehicle and locks the IMEI once one is chosen', async () => {
    api.createVehicle.and.returnValue(of(50));
    const f = await open(null);
    const el: HTMLElement = f.nativeElement;
    const existing = el.querySelector('select[name=existing]') as HTMLSelectElement;
    expect(existing.options.length).toBe(2);

    existing.selectedIndex = 1;
    existing.dispatchEvent(new Event('change'));
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();

    expect(f.componentInstance.m.existingDeviceId).toBe(12);
    expect((el.querySelector('input[name=imei]') as HTMLInputElement).disabled).toBeTrue();
    f.componentInstance.m.registrationNo = 'LEA-9';
    f.componentInstance.m.roadTaxExpiryDate = '2027-06-30';
    f.componentInstance.save();
    expect(api.createVehicle).toHaveBeenCalledWith(jasmine.objectContaining({ registrationNo: 'LEA-9', existingDeviceId: 12, roadTaxExpiryDate: '2027-06-30' }));
  });

  it('locks the price until a currency is chosen, and the tracker once one is linked', async () => {
    api.vehicleForm.and.returnValue(of({ ...STORED }));
    const f = await open({ live: { id: 42, plate: 'LEB-8825' } } as Partial<VehicleDetail>);
    const el: HTMLElement = f.nativeElement;

    expect((el.querySelector('input[name=price]') as HTMLInputElement).disabled).toBeTrue();
    expect((el.querySelector('input[name=imei]') as HTMLInputElement).disabled).toBeTrue();
    expect(el.textContent).toContain('Change it in GPS → Devices');
    expect(el.querySelector('select[name=existing]')).toBeNull();
    expect(api.freeTrackers).not.toHaveBeenCalled();

    // Choose the currency the way a person does: in the dropdown (option 0 is "Not set").
    const currency = el.querySelector('select[name=cur]') as HTMLSelectElement;
    currency.selectedIndex = 1;
    currency.dispatchEvent(new Event('change'));
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    expect(f.componentInstance.m.purchaseCurrencyCode).toBe('PKR');
    expect((el.querySelector('input[name=price]') as HTMLInputElement).disabled).toBeFalse();
  });
});
