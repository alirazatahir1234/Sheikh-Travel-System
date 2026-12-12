# Alert SMS (SheikhGo)

Every vehicle alert that shows in the app can also go out as an SMS: ignition ON / OFF, geofence
entry / exit and the other geofence rules, overspeed, offline, SOS, harsh braking, power cut, tow,
tamper, low battery, low fuel, fuel fraud, fleet anomaly and fatigue.

An SMS leaves the server only when **all four** of these are true:

1. The server has an SMS gateway (`Notifications:Sms:Enabled=true` and a provider).
2. The company has "SMS Notifications" on (Settings → Notifications). **Off by default.**
3. The user has SMS on (Notification Center, and the SMS column in GPS Alerts → Prefs).
4. The recipient has a valid mobile number.

`GET api/notifications/sms/status` tells the signed-in user which of these is missing.

## Pipeline

```text
GPS position / Traccar event / hosted monitor
   → NotificationDecisionEngine        rule (AiCooldownRules), company switch, quiet hours, cooldown
   → NotificationRecipientResolver     who gets it (below)
   → AlertSmsWriter + AlertSmsComposer one SMS text, 160 characters or less
   → Notifications row (Channel = 'Sms', DeliveryStatus = 'Pending')
   → NotificationDispatchHostedService
   → SmsNotificationSender             company switch, +92 number, caps
   → gateway (AndroidGateway | Http | Console)
   → SmsSendLog row
```

Guardian AI has its own pipeline (`NotificationDeliveries`) and uses the same sender, the same
company switch, the same caps and the same `SmsSendLog`.

## Gateway setup

The API runs on a server without a SIM, so a mobile number alone cannot send SMS. Pick one provider.

| Provider | What it is | Use it for |
|---|---|---|
| `Console` | Writes a log line. Nothing is sent. The SMS is marked `Unconfigured`. | Development (default) |
| `AndroidGateway` | A spare Android phone with a SIM, running the open-source "SMS Gateway for Android" app. SheikhGo calls its API; the phone sends the SMS from its own number. | One fleet, going live fast |
| `Http` | Any gateway with a JSON or form HTTP API (for example a branded-SMS account from a mobile operator). | All companies, sender name "SheikhGo" |

### Settings

Names are shown as configuration keys. On the VM use environment variables with `__` in place of `:`
(`Notifications__Sms__Enabled`). Locally use `dotnet user-secrets`. **Never put the username,
password or API key in `appsettings.json` or in git.**

| Key | Default | Meaning |
|---|---|---|
| `Notifications:Sms:Enabled` | `false` | Master switch for the server |
| `Notifications:Sms:Provider` | `Console` | `Console`, `AndroidGateway` or `Http` |
| `Notifications:Sms:DefaultCountryCode` | `92` | Used to turn `0301…` into `+92301…` |
| `Notifications:Sms:DailyCapPerCompany` | `300` | SMS per company in 24 hours. `0` = no cap |
| `Notifications:Sms:HourlyCapPerNumber` | `20` | SMS per number in 1 hour. `0` = no cap |
| `Notifications:Sms:AndroidGateway:BaseUrl` | `https://api.sms-gate.app/3rdparty/v1` | Cloud server of the app, or your own private server |
| `Notifications:Sms:AndroidGateway:Username` | empty | **Secret.** Shown in the app on the phone |
| `Notifications:Sms:AndroidGateway:Password` | empty | **Secret.** Shown in the app on the phone |
| `Notifications:Sms:AndroidGateway:TtlSeconds` | `900` | The phone drops an SMS it could not send within this time |
| `Notifications:Sms:AndroidGateway:SimNumber` | not set | `1`–`3` to force a SIM slot on a dual-SIM phone |
| `Notifications:Sms:Http:*` | empty | `BaseUrl`, `ApiKey`, `ApiKeyHeader`, `AuthScheme`, `Username`, `Password`, `From`, `ToField`, `BodyField`, `FromField`, `ContentType` |

### Phone gateway, step by step

1. Take a spare Android phone. Put in the SIM with an SMS bundle. Keep it on charge and online.
2. Install "SMS Gateway for Android" (https://docs.sms-gate.app/). Turn on **Cloud server**. The app
   shows a username and a password.
3. In Android settings, turn battery saving **off** for the app, or Android stops it after a while.
4. On the server set `Enabled=true`, `Provider=AndroidGateway`, and the username and password.
   Restart the API.
5. In the ERP: Settings → Notifications → turn on "SMS Notifications" for the company.
6. GPS Alerts → Prefs → **Send test SMS**.

Things to know about this path:

- In cloud mode the text and the phone number of every SMS pass through the server of that
  open-source project on the way to the phone. To keep them in-house, run the project's private
  server and point `BaseUrl` at it.
- SMS come from the SIM's plain number, not from "SheikhGo".
- Mobile operators block SIMs that send too many SMS. The caps above are the guard; do not set
  them to `0` on this path.
- If the phone is off, nothing is sent. See "What Sent means".

## Who gets the SMS

For an alert about a vehicle:

- Admin, Dispatcher and OWNER users of the company, each on the number in their own profile;
- the vehicle's owner user;
- the vehicle's Guardian **Owner Phone**, also when that number has no user account
  (`Notifications.RecipientPhone`). Skipped when the zone or the caller names its own recipients.

One number gets one SMS per alert, also when it belongs to two of the above. Numbers are compared
after conversion to `+92…`. A driver-only user gets the in-app alert, never the SMS.

Every recipient query filters on `TenantId`. An SMS is never sent without a company.

## The SMS text

`AlertSmsComposer` writes one SMS, English, GSM-7, 160 characters or less, in the company's time zone:

```text
SheikhGo: LEB-8825 Ignition ON 14:32 12-Dec. Near Model Town, Lahore. Driver Ali. https://maps.google.com/?q=31.48,74.32
SheikhGo: LEB-8825 EXITED "Office Zone" 14:32 12-Dec. Driver Ali. 42 km/h. https://maps.google.com/?q=31.48,74.32
```

When the text is too long, parts are dropped in this order: speed, driver, place. The plate, the
event, the time and the map link stay. A text that starts with `SheikhGo: ` is sent as it is.

## Rules per alert type

`AiCooldownRules` decides the cooldown, the minimum priority and the channels an alert type may use.
An SMS needs **priority 3 or higher**. A company's own rule (a row with its `TenantId`) wins over the
global rule and is never changed by a migration.

| Alert type | SMS by default | Note |
|---|---|---|
| `ignition_on`, `ignition_off` | yes | |
| `geofence_enter`, `geofence_exit`, `geofence_dwell`, `geofence_overspeed`, `geofence_idle`, `geofence_after_hours_exit` | yes | A zone with channel chips sends on exactly those chips. A zone with no chip sends in-app, push and SMS. |
| `speed_exceeded`, `vehicle_offline`, `low_fuel`, `low_battery` | yes | |
| `sos`, `power_cut`, `tow`, `tamper` | yes | Priority 4: never held back by a cap |
| `harsh_braking`, `harsh_acceleration`, `alarm` | yes | |
| `gps_lost`, `gps_unreliable`, `online` | no | In-app only (too frequent) |

Old events are saved in the Alerts list but not announced, so a tracker that uploads stored
positions does not send a burst of late SMS:

- ignition events that arrive through the Traccar event sync: older than 5 minutes;
- low battery, low fuel, harsh acceleration, `alarm`, GPS lost / unreliable, online: older than
  30 minutes. Power cut, tow and tamper are announced at any age.

### Vehicles armed in Guardian AI

For `ignition_on`, `geofence_exit` and `vehicle_offline` on a vehicle that is armed in Guardian with
that Guardian alert on, the normal notification is not sent: Guardian sends its own. Guardian sends
an SMS only when its risk score is above 60. So an armed vehicle can show an ignition alert in
Guardian without any SMS. Power cut, tow and tamper are always sent by the normal pipeline, so an
armed vehicle can get two SMS for those (one from each pipeline).

## Caps

Counted from `SmsSendLog`, so they hold across restarts and across both pipelines.

- Over the cap: the SMS is marked `Skipped` with the reason. The in-app alert still shows.
- Priority 4 alerts are never held back by a cap.
- Test SMS: three per user per hour.

## What "Sent" means

| Status | Meaning |
|---|---|
| `Sent` | The gateway accepted the SMS. With the phone gateway this is **not** proof of delivery: a phone that is switched off still shows `Sent`, and the SMS is dropped after `TtlSeconds`. |
| `Skipped` | Not sent on purpose: company switch off, or a cap reached. The reason is on the row. |
| `Failed` | No number, a number that is not a valid mobile number, or the gateway refused. The dispatch service tries up to 3 times. |
| `Unconfigured` | The server has no gateway (`Enabled=false` or `Provider=Console`). |

`sms/status` returns `gatewayLastSeenUtc` for the phone gateway: when the phone last talked to its
server. A value older than a few minutes means the phone is offline.

The ERP page Notifications → History lists every SMS with its status and reason. A recipient
without a user account shows as `Owner phone ***567`.

## Endpoints

| Endpoint | Permission | Use |
|---|---|---|
| `GET api/notifications/sms/status` | `Notification.View` | Gateway ready, company switch, my switch, my number (masked), used in 24 hours, cap, and the reason when blocked: `gateway_off`, `company_off`, `user_off`, `no_phone`, `invalid_phone`, `daily_limit` |
| `POST api/notifications/sms/test` | `Notification.Manage` | One test SMS to my own profile number |

The company is taken from the signed-in user's token, never from the request.

## Privacy

Full phone numbers are never written to logs or to `SmsSendLog`. The log keeps a SHA-256 hash (to
count per number) and the last three digits (to show). `Notifications.RecipientPhone` holds the
full number of an Owner Phone that has no user account; it is shown masked.

## Migrations

| Migration | What it does |
|---|---|
| `SmsSendLogMigration` | Creates `SmsSendLog` |
| `AlertSmsChannelsMigration` | Adds `Notifications.RecipientPhone`; adds SMS to the global rules for overspeed, offline, low fuel and low battery **only where the rule still has its original value**; adds the global geofence rules |
| `NotificationPreferencesMigration` | Creates `TenantNotificationEventPreferences` (per-company switch per alert type) |

All three can run more than once.

## Read-only checks

SELECT only. Replace `@TenantId` and `@UserId`. None of these returns a full phone number.

```sql
-- 1. SMS of the last 7 days by status
SELECT DeliveryStatus, COUNT(*) AS Total, MAX(CreatedAt) AS LastAtUtc
FROM Notifications
WHERE TenantId = @TenantId AND Channel = 'Sms'
  AND CreatedAt > DATEADD(DAY, -7, SYSUTCDATETIME())
GROUP BY DeliveryStatus;

-- 2. What the engine decided for ignition and geofence alerts
SELECT TOP 50 CreatedAt, EventType, Decision, Reason, Priority, ChannelsJson
FROM AiDecisionAudit
WHERE TenantId = @TenantId
  AND (EventType LIKE 'ignition%' OR EventType LIKE 'geofence%')
ORDER BY CreatedAt DESC;

-- 3. Alert types where this user's SMS is off
SELECT a.AlertType, a.SmsEnabled, a.UpdatedAt
FROM AlertSettings a
JOIN Users u ON u.Id = a.UserId
WHERE u.TenantId = @TenantId AND a.UserId = @UserId AND a.SmsEnabled = 0;

-- 4. Is a number saved on each user's profile (last three digits only)
SELECT Id,
       CASE WHEN Phone IS NULL OR LTRIM(RTRIM(Phone)) = '' THEN 'empty'
            ELSE '***' + RIGHT(LTRIM(RTRIM(Phone)), 3) END AS Phone
FROM Users
WHERE TenantId = @TenantId AND IsDeleted = 0;

-- 5. The company SMS switch
SELECT TenantId, Value
FROM PlatformSettings
WHERE TenantId = @TenantId AND Category = 'Notifications' AND [Key] = 'SmsEnabled' AND IsActive = 1;

-- 6. After go-live: what the sender did in the last 24 hours
SELECT Source, Status, Reason, COUNT(*) AS Total
FROM SmsSendLog
WHERE TenantId = @TenantId AND CreatedAt > DATEADD(HOUR, -24, SYSUTCDATETIME())
GROUP BY Source, Status, Reason;
```

## Not built

- SMS quota and billing per subscription plan. Only the safety caps above limit volume.
- Delivery receipts from the phone gateway (the status stays `Sent`).
- Urdu SMS text (an Urdu SMS holds 70 characters, so one alert would cost two or three SMS).
- SMS sent by the tracker's own SIM. SheikhGo does not control those; one event can produce one SMS
  from the tracker and one from SheikhGo.
