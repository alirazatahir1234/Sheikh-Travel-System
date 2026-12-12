/// Why an alert SMS cannot reach the signed-in user right now.
/// The API sends these as strings (SmsBlockedReasons on the server).
enum SmsBlockedReason {
  gatewayOff,
  companyOff,
  userOff,
  noPhone,
  invalidPhone,
  dailyLimit,

  /// A reason this app version does not know yet: the server's own text is shown.
  other,
}

SmsBlockedReason? smsBlockedReasonFromApi(Object? value) {
  switch (value?.toString()) {
    case null:
    case '':
      return null;
    case 'gateway_off':
      return SmsBlockedReason.gatewayOff;
    case 'company_off':
      return SmsBlockedReason.companyOff;
    case 'user_off':
      return SmsBlockedReason.userOff;
    case 'no_phone':
      return SmsBlockedReason.noPhone;
    case 'invalid_phone':
      return SmsBlockedReason.invalidPhone;
    case 'daily_limit':
      return SmsBlockedReason.dailyLimit;
    default:
      return SmsBlockedReason.other;
  }
}

/// `GET notifications/sms/status`: can alert SMS reach my own number, and if not, why.
class SmsAlertStatus {
  const SmsAlertStatus({
    required this.userSmsEnabled,
    this.gatewayReady = true,
    this.companySmsEnabled = true,
    this.phoneMasked,
    this.blockedReason,
    this.blockedMessage,
  });

  factory SmsAlertStatus.fromJson(Map<String, dynamic> json) => SmsAlertStatus(
        gatewayReady: json['gatewayReady'] == true,
        companySmsEnabled: json['companySmsEnabled'] == true,
        userSmsEnabled: json['userSmsEnabled'] == true,
        phoneMasked: json['phoneMasked'] as String?,
        blockedReason: smsBlockedReasonFromApi(json['blockedReason']),
        blockedMessage: json['blockedMessage'] as String?,
      );

  final bool gatewayReady;
  final bool companySmsEnabled;

  /// The user's own SMS switch (Notification preferences).
  final bool userSmsEnabled;

  /// Last three digits only, e.g. `***567`. The full number never reaches the app.
  final String? phoneMasked;
  final SmsBlockedReason? blockedReason;
  final String? blockedMessage;

  /// The digits to show after "the number ending".
  String get phoneEnding => (phoneMasked ?? '').replaceAll('*', '').trim();

  /// True when something other than the user's own switch stops the SMS.
  bool get blockedByOthers =>
      blockedReason != null && blockedReason != SmsBlockedReason.userOff;

  SmsAlertStatus withUserSwitch(bool enabled) => SmsAlertStatus(
        gatewayReady: gatewayReady,
        companySmsEnabled: companySmsEnabled,
        userSmsEnabled: enabled,
        phoneMasked: phoneMasked,
        blockedReason: blockedReason == SmsBlockedReason.userOff && enabled
            ? null
            : blockedReason,
        blockedMessage: blockedMessage,
      );
}

/// `POST notifications/sms/test`
class SmsTestResult {
  const SmsTestResult({required this.sent, this.message});

  factory SmsTestResult.fromJson(Map<String, dynamic> json) => SmsTestResult(
        sent: json['sent'] == true,
        message: json['message'] as String?,
      );

  final bool sent;
  final String? message;
}
