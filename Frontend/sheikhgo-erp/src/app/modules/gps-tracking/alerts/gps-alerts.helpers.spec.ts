import { describeSmsStatus } from './gps-alerts.helpers';
import { SmsAlertStatus } from '../../../core/models/notification.model';

function status(overrides: Partial<SmsAlertStatus> = {}): SmsAlertStatus {
  return {
    gatewayReady: true,
    provider: 'AndroidGateway',
    companySmsEnabled: true,
    userSmsEnabled: true,
    phoneMasked: '***567',
    phoneValid: true,
    sentLast24Hours: 12,
    dailyCap: 300,
    blockedReason: null,
    blockedMessage: null,
    gatewayLastSeenUtc: null,
    ...overrides
  };
}

describe('GPS Alerts Prefs: SMS line', () => {
  it('says which number alert SMS goes to, showing only its last digits', () => {
    const line = describeSmsStatus(status());

    expect(line.ok).toBeTrue();
    expect(line.headline).toBe('SMS alerts go to the number ending 567');
    expect(line.detail).toContain('12 of 300');
  });

  it('gives the one reason SMS cannot go out, in the server\'s words', () => {
    const line = describeSmsStatus(status({
      companySmsEnabled: false,
      blockedReason: 'company_off',
      blockedMessage: 'SMS is switched off for your company. Turn on "SMS Notifications" in Settings → Notifications.'
    }));

    expect(line.ok).toBeFalse();
    expect(line.headline).toBe('SMS alerts cannot reach you');
    expect(line.detail).toContain('Settings → Notifications');
  });

  it('still reads sensibly when the number is unknown or the reason has no text', () => {
    expect(describeSmsStatus(status({ phoneMasked: null })).headline).toBe('SMS alerts go to your profile phone');
    expect(describeSmsStatus(status({ blockedReason: 'no_phone' })).detail).toBe('SMS cannot be sent right now.');
  });
});
