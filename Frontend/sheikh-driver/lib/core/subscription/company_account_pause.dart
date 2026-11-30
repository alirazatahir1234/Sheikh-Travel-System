import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// The `code` values of the API's HTTP 402 answers. The app decides by the
/// code, never by the wording (mirrors `SubscriptionBlockCodes` on the API).
abstract final class SubscriptionBlockCodes {
  static const readOnly = 'SUBSCRIPTION_READ_ONLY';
  static const suspended = 'SUBSCRIPTION_SUSPENDED';
  static const billingScopeOnly = 'BILLING_SCOPE_ONLY';
  static const moduleNotLicensed = 'MODULE_NOT_LICENSED';
  static const limitReached = 'LIMIT_REACHED';
  static const deviceLicenceSuspended = 'DEVICE_LICENCE_SUSPENDED';

  static const all = <String>{
    readOnly,
    suspended,
    billingScopeOnly,
    moduleNotLicensed,
    limitReached,
    deviceLicenceSuspended,
  };

  /// The whole company is paused: nothing but SOS and location works.
  static bool pausesTheCompany(String code) =>
      code == suspended || code == billingScopeOnly;
}

/// What a 402 answer says.
@immutable
class SubscriptionBlock {
  const SubscriptionBlock({required this.code, required this.message});

  final String code;
  final String message;

  bool get pausesTheCompany => SubscriptionBlockCodes.pausesTheCompany(code);
}

/// Reads the API's `application/problem+json` body of a 402. Returns null for
/// any other status, an unknown code, or a body that is not a JSON object.
SubscriptionBlock? readSubscriptionBlock(int? statusCode, Object? body) {
  if (statusCode != 402 || body is! Map) return null;
  final code = body['code']?.toString() ?? '';
  if (!SubscriptionBlockCodes.all.contains(code)) return null;
  final message =
      (body['detail'] ?? body['message'] ?? body['title'])?.toString() ?? '';
  return SubscriptionBlock(code: code, message: message.trim());
}

/// Routes that stay open while the company account is paused. SOS is a safety
/// feature: it is never taken away by a billing state.
bool isOpenWhilePaused(String location) =>
    location == accountPausedRoute ||
    location == '/sos' ||
    location.startsWith('/sos/');

const accountPausedRoute = '/account-paused';

/// Where a signed-in user is sent while the company account is paused, or null
/// when the current page may stay. Pure, so the rule is testable on its own.
String? pausedRedirect({
  required bool isPaused,
  required bool isLoggedIn,
  required String location,
}) {
  if (!isLoggedIn) return null;
  if (isPaused) return isOpenWhilePaused(location) ? null : accountPausedRoute;
  // Not paused any more: leave the notice.
  return location == accountPausedRoute ? '/dashboard' : null;
}

/// Tells the router that the API answered "company account paused" (HTTP 402).
/// Same shape as [SessionInvalidationNotifier]: the HTTP client raises it, the
/// router listens, and neither depends on the other.
class CompanyAccountPauseNotifier extends ChangeNotifier {
  SubscriptionBlock? _block;

  bool get isPaused => _block != null;
  SubscriptionBlock? get block => _block;

  void pause(SubscriptionBlock block) {
    if (!block.pausesTheCompany) return;
    if (_block?.code == block.code && _block?.message == block.message) return;
    _block = block;
    notifyListeners();
  }

  /// The company is active again, or the user signed out.
  void resume() {
    if (_block == null) return;
    _block = null;
    notifyListeners();
  }
}

final companyAccountPauseProvider =
    ChangeNotifierProvider<CompanyAccountPauseNotifier>(
  (_) => CompanyAccountPauseNotifier(),
);

/// Watches every failed call for the API's 402 "company paused" answer. The
/// error still reaches the caller; this only raises the app-wide notice.
class SubscriptionPauseInterceptor extends Interceptor {
  SubscriptionPauseInterceptor(this._notifier);

  final CompanyAccountPauseNotifier _notifier;

  @override
  void onError(DioException err, ErrorInterceptorHandler handler) {
    final block = readSubscriptionBlock(
      err.response?.statusCode,
      err.response?.data,
    );
    if (block != null && block.pausesTheCompany) {
      _notifier.pause(block);
    }
    handler.next(err);
  }
}
