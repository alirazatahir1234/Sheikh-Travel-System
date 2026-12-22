import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of } from 'rxjs';
import { GpsSimAlertManagementComponent } from './gps-sim-alert-management.component';
import {
  CustomerAlertContact,
  DeviceSimStatusItem,
  GpsSimAlertsService,
  SimNotificationRule
} from '../../../core/services/gps-sim-alerts.service';
import { AuthService } from '../../../core/services/auth.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';

function rule(eventType: string, priority: string, supportsAutoCall: boolean, extra: Partial<SimNotificationRule> = {}): SimNotificationRule {
  return {
    id: 0, vehicleId: null, eventType, eventLabel: eventType, eventSummary: '', priority,
    isEnabled: true, trackerSimSmsEnabled: false, serverSmsFallbackEnabled: false, autoCallMode: 'Off',
    pushEnabled: true, geofenceEvaluationMode: 'ServerSide', cooldownSeconds: 60, speedThresholdKmh: null,
    language: 'en', supportsAutoCall, ...extra
  } as SimNotificationRule;
}

function device(id: number, vehicleId: number, canCall: boolean): DeviceSimStatusItem {
  return {
    gpsDeviceId: id, vehicleId, vehicleName: 'Car', plateNumber: `P${id}`, deviceName: `T${id}`, uniqueId: '0',
    catalogKey: 'jimi_ev26r', brandName: 'Jimi IoT', modelName: 'EV26R', simNumber: null, simOperator: null,
    isOnline: true, isTraccarLinked: true, lastSeenAt: null, supportsDirectTrackerSms: true,
    supportsDirectTrackerVoiceCall: canCall, firmwareVerificationStatus: 'Verified', syncedContactsCount: 0,
    hasCapabilityProfile: true
  } as DeviceSimStatusItem;
}

function contact(id: number, slotIndex: number, vehicleId: number | null): CustomerAlertContact {
  return { id, slotIndex, vehicleId, isActive: true, contactName: `C${id}`, phoneNumber: '+923000000000' } as CustomerAlertContact;
}

describe('GpsSimAlertManagementComponent rules and slots', () => {
  let component: GpsSimAlertManagementComponent;
  let api: jasmine.SpyObj<GpsSimAlertsService>;

  beforeEach(() => {
    api = jasmine.createSpyObj<GpsSimAlertsService>('GpsSimAlertsService', ['saveRules', 'getRules']);
    api.saveRules.and.returnValue(of(void 0) as Observable<void>);
    api.getRules.and.returnValue(of([]));
    TestBed.configureTestingModule({
      imports: [GpsSimAlertManagementComponent],
      providers: [
        provideRouter([]),
        { provide: GpsSimAlertsService, useValue: api },
        { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: UiToastService, useValue: jasmine.createSpyObj('UiToastService', ['success', 'error', 'warning']) }
      ]
    });
    component = TestBed.createComponent(GpsSimAlertManagementComponent).componentInstance;
  });

  it('Enable All SIM SMS saves at once and leaves server-side geofence rows alone', () => {
    component.rules = [rule('ignition_on', 'Normal', false), rule('geofence_exit', 'High', false)];
    component.toggleAllTrackerSms(true);

    expect(api.saveRules).toHaveBeenCalledTimes(1);
    const saved = api.saveRules.calls.mostRecent().args[1];
    expect(saved.find(r => r.eventType === 'ignition_on')!.trackerSimSmsEnabled).toBeTrue();
    expect(saved.find(r => r.eventType === 'geofence_exit')!.trackerSimSmsEnabled).toBeFalse();
    expect(component.rulesNeedTrackerSync).toBeTrue();
  });

  it('Enable Critical Auto-Calls only touches Critical rows that can call', () => {
    component.dashboard = { deviceSimStatuses: [device(1, 10, true)] } as never;
    component.rules = [
      rule('power_cut', 'Critical', true),
      rule('vehicle_movement', 'High', true),
      rule('ignition_on', 'Critical', false)
    ];
    component.toggleAllAutoCalls(true);

    const saved = api.saveRules.calls.mostRecent().args[1];
    expect(saved.find(r => r.eventType === 'power_cut')!.autoCallMode).toBe('TrackerSim');
    expect(saved.find(r => r.eventType === 'vehicle_movement')!.autoCallMode).toBe('Off');
    expect(saved.find(r => r.eventType === 'ignition_on')!.autoCallMode).toBe('Off');
  });

  it('Enable Critical Auto-Calls does nothing when no tracker in scope can call', () => {
    component.dashboard = { deviceSimStatuses: [device(1, 10, false)] } as never;
    component.rules = [rule('power_cut', 'Critical', true)];
    component.toggleAllAutoCalls(true);

    expect(api.saveRules).not.toHaveBeenCalled();
  });

  it('a new contact gets the next SOS slot free on its trackers', () => {
    component.contacts = [contact(1, 1, null), contact(2, 2, 10)];
    expect(component.nextFreeSlot(10)).toBe(3);
    expect(component.nextFreeSlot(20)).toBe(2);
    expect(component.nextFreeSlot(null)).toBe(3);
  });
});
