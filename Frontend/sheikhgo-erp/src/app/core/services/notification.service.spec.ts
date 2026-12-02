import { HttpClient } from '@angular/common/http';
import { NotificationService } from './notification.service';
import { AuthService } from './auth.service';
import { UiToastService } from '../../shared/components/ui/toast/ui-toast.service';

describe('NotificationService popup', () => {
  let toast: jasmine.SpyObj<UiToastService>;
  let service: NotificationService;
  let visibility: DocumentVisibilityState;

  beforeEach(() => {
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['info']);
    service = new NotificationService({} as HttpClient, {} as AuthService, toast);
    visibility = 'visible';
    spyOnProperty(document, 'visibilityState', 'get').and.callFake(() => visibility);
  });

  it('shows one toast when the same alert arrives on InApp, Browser and Push', () => {
    const t0 = 1_000_000;
    service.popup('Ignition ON', 'Vehicle BWY 217: ignition / ACC turned ON.', t0);
    service.popup('Ignition ON', 'Vehicle BWY 217: ignition / ACC turned ON.', t0 + 200);
    service.popup('Ignition ON', 'Vehicle BWY 217: ignition / ACC turned ON.', t0 + 900);

    expect(toast.info).toHaveBeenCalledTimes(1);
  });

  it('shows the next ignition change, and the same alert again after the window', () => {
    const t0 = 2_000_000;
    service.popup('Ignition ON', 'Vehicle A: ON', t0);
    service.popup('Ignition OFF', 'Vehicle A: OFF', t0 + 1_000);
    service.popup('Ignition ON', 'Vehicle A: ON', t0 + 11_000);

    expect(toast.info).toHaveBeenCalledTimes(3);
  });

  it('uses no in-page toast while the tab is in the background', () => {
    visibility = 'hidden';
    service.popup('Ignition OFF', 'Vehicle A: OFF', 3_000_000);

    expect(toast.info).not.toHaveBeenCalled();
  });
});
