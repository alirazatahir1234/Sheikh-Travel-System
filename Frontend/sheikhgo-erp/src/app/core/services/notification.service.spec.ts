import { HttpClient } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { NotificationService } from './notification.service';
import { AuthService } from './auth.service';
import { UiToastService } from '../../shared/components/ui/toast/ui-toast.service';
import { Notification, NotificationType } from '../models/notification.model';

describe('NotificationService', () => {
  let toast: jasmine.SpyObj<UiToastService>;
  let http: jasmine.SpyObj<HttpClient>;
  let auth: jasmine.SpyObj<AuthService>;
  let service: NotificationService;
  let visibility: DocumentVisibilityState;

  beforeEach(() => {
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['info']);
    http = jasmine.createSpyObj<HttpClient>('HttpClient', ['get', 'post']);
    auth = jasmine.createSpyObj<AuthService>('AuthService', ['isLoggedIn', 'logout', 'getToken']);
    auth.isLoggedIn.and.returnValue(true);
    service = new NotificationService(http, auth, toast);
    visibility = 'visible';
    spyOnProperty(document, 'visibilityState', 'get').and.callFake(() => visibility);
  });

  it('shows one toast when the same alert arrives on InApp, Browser and Push', () => {
    const t0 = 1_000_000;
    service.popup('Ignition ON: Ignition ON', 'Vehicle BWY 217: ignition / ACC turned ON.', t0);
    service.popup('Ignition ON', 'Vehicle BWY 217: ignition / ACC turned ON.', t0 + 200);
    service.popup('Ignition ON', 'Vehicle BWY 217: ignition / ACC turned ON.', t0 + 900);

    expect(toast.info).toHaveBeenCalledTimes(1);
    expect(toast.info).toHaveBeenCalledWith('Vehicle BWY 217: ignition / ACC turned ON.', 'Ignition ON');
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

  it('deduplicates multi-channel sibling rows and collapses duplicate title prefixes in getAll()', () => {
    const items: Notification[] = [
      {
        id: 104,
        title: 'Ignition OFF: Ignition OFF',
        message: 'Vehicle LEB-8828: ignition / ACC turned OFF.',
        type: NotificationType.EngineCommandSent,
        isRead: false,
        referenceId: 88,
        channel: 'Sms',
        templateKey: 'ignition_off_alert',
        createdAt: '2026-12-04T07:35:03Z'
      },
      {
        id: 103,
        title: 'Ignition OFF: Ignition OFF',
        message: 'Vehicle LEB-8828: ignition / ACC turned OFF.',
        type: NotificationType.EngineCommandSent,
        isRead: false,
        referenceId: 88,
        channel: 'Push',
        templateKey: 'ignition_off_alert',
        createdAt: '2026-12-04T07:35:02Z'
      },
      {
        id: 102,
        title: 'Ignition OFF: Ignition OFF',
        message: 'Vehicle LEB-8828: ignition / ACC turned OFF.',
        type: NotificationType.EngineCommandSent,
        isRead: false,
        referenceId: 88,
        channel: 'Browser',
        templateKey: 'ignition_off_alert',
        createdAt: '2026-12-04T07:35:01Z'
      },
      {
        id: 101,
        title: 'Ignition OFF: Ignition OFF',
        message: 'Vehicle LEB-8828: ignition / ACC turned OFF.',
        type: NotificationType.EngineCommandSent,
        isRead: false,
        referenceId: 88,
        channel: 'InApp',
        templateKey: 'ignition_off_alert',
        createdAt: '2026-12-04T07:35:00Z'
      }
    ];

    http.get.and.returnValue(of({
      items,
      totalCount: 4,
      page: 1,
      pageSize: 20,
      totalPages: 1
    }));

    let resultItems: Notification[] = [];
    let resultTotal = 0;
    service.getAll({ page: 1, pageSize: 20 }).subscribe(res => {
      resultItems = res.items;
      resultTotal = res.totalCount;
    });

    expect(resultItems.length).toBe(1);
    expect(resultItems[0].id).toBe(101);
    expect(resultItems[0].channel).toBe('InApp');
    expect(resultItems[0].title).toBe('Ignition OFF');
    expect(resultTotal).toBe(1);
  });

  it('preserves channel-specific rows when an explicit channel filter is selected', () => {
    const items: Notification[] = [
      {
        id: 104,
        title: 'Ignition OFF: Ignition OFF',
        message: 'Vehicle LEB-8828: ignition / ACC turned OFF.',
        type: NotificationType.EngineCommandSent,
        isRead: false,
        referenceId: 88,
        channel: 'Sms',
        templateKey: 'ignition_off_alert',
        createdAt: '2026-12-04T07:35:03Z'
      }
    ];

    http.get.and.returnValue(of({
      items,
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1
    }));

    let resultItems: Notification[] = [];
    service.getAll({ channel: 'Sms' }).subscribe(res => {
      resultItems = res.items;
    });

    expect(resultItems.length).toBe(1);
    expect(resultItems[0].channel).toBe('Sms');
    expect(resultItems[0].title).toBe('Ignition OFF');
  });

  it('reads where alert SMS goes from notifications/sms/status', () => {
    http.get.and.returnValue(of({
      gatewayReady: true, provider: 'AndroidGateway', companySmsEnabled: true, userSmsEnabled: true,
      phoneMasked: '***567', phoneValid: true, sentLast24Hours: 4, dailyCap: 300,
      blockedReason: null, blockedMessage: null, gatewayLastSeenUtc: null
    }));

    let masked: string | null | undefined;
    service.getSmsAlertStatus().subscribe(s => (masked = s?.phoneMasked));

    expect(http.get.calls.mostRecent().args[0]).toMatch(/\/notifications\/sms\/status$/);
    expect(masked).toBe('***567');
  });

  it('gives no SMS status, and no error, when it cannot be read', () => {
    http.get.and.returnValue(throwError(() => ({ status: 403 })));

    let status: unknown = 'unset';
    service.getSmsAlertStatus().subscribe(s => (status = s));

    expect(status).toBeNull();
  });

  it('sends the test SMS with an empty body: the number comes from the signed-in user on the server', () => {
    http.post.and.returnValue(of({ sent: true, status: 'Sent', message: 'Test SMS sent', phoneMasked: '***567' }));

    let sent = false;
    service.sendTestSms().subscribe(r => (sent = r.sent));

    expect(http.post.calls.mostRecent().args[0]).toMatch(/\/notifications\/sms\/test$/);
    expect(http.post.calls.mostRecent().args[1]).toEqual({});
    expect(sent).toBeTrue();
  });
});
