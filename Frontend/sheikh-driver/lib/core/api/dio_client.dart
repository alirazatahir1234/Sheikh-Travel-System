import 'dart:convert';
import 'dart:io';
import 'package:crypto/crypto.dart';
import 'package:dio/dio.dart';
import 'package:dio/io.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import '../config/app_config.dart';
import '../errors/app_exception.dart';
import '../errors/error_handler.dart';
import '../subscription/company_account_pause.dart';
import 'api_endpoints.dart';

const _accessTokenKey = 'fleet_access_token';
const _refreshTokenKey = 'fleet_refresh_token';
const _legacyAccessTokenKey = 'driver_access_token';
const _legacyRefreshTokenKey = 'driver_refresh_token';
const _sessionKey = 'fleet_session';

/// Super Admin company filter: secure-storage key read for `X-Tenant-Id`.
const platformCompanyFilterStorageKey = 'platform_company_filter_id';

/// Super Admin company filter: Hive prefs key prefix (per-user keys are
/// `platformCompanyFilterId:<tenantId>:<userId>`).
const platformCompanyFilterHiveKey = 'platformCompanyFilterId';

/// Signals that the server rejected the saved refresh token. Keeping this
/// separate from the HTTP client avoids a dependency cycle with AuthRepository.
final sessionInvalidationProvider =
    ChangeNotifierProvider<SessionInvalidationNotifier>(
  (_) => SessionInvalidationNotifier(),
);

enum SessionTerminationReason {
  expiredToken,
  refreshRejected,
  manual,
}

class SessionInvalidationNotifier extends ChangeNotifier {
  bool _isTerminating = false;
  SessionTerminationReason? _reason;

  bool get isTerminating => _isTerminating;
  SessionTerminationReason? get reason => _reason;

  bool requestTermination(SessionTerminationReason reason) {
    if (_isTerminating) return false;
    _isTerminating = true;
    _reason = reason;
    notifyListeners();
    return true;
  }

  void completeTermination() {
    _isTerminating = false;
    _reason = null;
  }
}

final secureStorageProvider = Provider(
  (_) => const FlutterSecureStorage(),
);

final dioProvider = Provider<Dio>((ref) {
  final storage = ref.read(secureStorageProvider);
  final sessionInvalidation = ref.read(sessionInvalidationProvider);
  // Azure/sslip TLS+RTT is often ~0.3–1.7s on Wi‑Fi and higher on cellular.
  // 20s was too tight when handshake stalls or the first auth/DB round-trip
  // is slow — Dio then surfaces connectionTimeout/receiveTimeout as
  // "Server is taking too long." Keep finite caps (no infinite waits).
  final options = BaseOptions(
    baseUrl: AppConfig.resolvedBaseUrl,
    connectTimeout: const Duration(seconds: 35),
    receiveTimeout: const Duration(seconds: 45),
    sendTimeout: const Duration(seconds: 35),
    headers: {
      // Do not hardcode Sheikh's `default` slug — the auth header
      // interceptor sets the logged-in company slug (JWT tenant_id remains
      // authoritative on API).
      if (AppConfig.hasExplicitTenantSlug)
        'X-Tenant-Slug': AppConfig.tenantSlug,
      'Content-Type': 'application/json',
      // Phone session: the API gives it the long, sliding sign-in lifetime
      // instead of the 7-day web one (customers were signed out weekly).
      'X-Client-Kind': 'mobile',
      'User-Agent': 'SheikhGoTracking/${AppConfig.appVersion} Flutter',
    },
  );
  final dio = Dio(options);
  applyTransportSecurity(dio);

  // Interceptor-free client for token refresh and the one post-refresh
  // retry. Calling back into [dio] from inside a QueuedInterceptor's onError
  // can deadlock when that inner call fails (its error waits behind ours).
  final plain = Dio(options.copyWith())
    ..httpClientAdapter = dio.httpClientAdapter;

  if (kDebugMode) {
    dio.interceptors.add(LogInterceptor(
      requestBody: true,
      responseBody: true,
      error: true,
      logPrint: (obj) => debugPrint('[API] $obj'),
    ));
  }

  final cancelTokens = <CancelToken>{};
  dio.interceptors.add(_RetryInterceptor(dio));
  dio.interceptors.add(_AuthHeaderInterceptor(storage, cancelTokens));
  dio.interceptors.add(
    _AuthRefreshInterceptor(
      plain,
      storage,
      sessionInvalidation,
      cancelTokens,
      ref.read(companyAccountPauseProvider),
    ),
  );
  // HTTP 402 "company account paused" raises the app-wide notice.
  dio.interceptors.add(
    SubscriptionPauseInterceptor(ref.read(companyAccountPauseProvider)),
  );

  return dio;
});

/// Applies TLS pinning (when configured) to any Dio instance — the main
/// client, the Workmanager isolate client and third-party clients — so no
/// path to the API skips the pin.
void applyTransportSecurity(Dio dio) {
  if (AppConfig.shouldPinCertificates) {
    _applyCertPinning(dio);
    debugPrint(
      '[Security] TLS pinning enabled (${AppConfig.certFingerprints.length} pin(s))',
    );
  } else if (AppConfig.isProd && !kDebugMode) {
    debugPrint(
      '[Security] WARNING: production build without CERT_PIN_* dart-defines',
    );
  }
}

/// Enforces leaf-certificate SHA-256 pins on every TLS handshake (not only
/// when the system rejects the cert — unlike badCertificateCallback alone).
///
/// Let's Encrypt leaf certificates rotate about every 60 days: ship at least
/// two pins (current + next) or pin a long-lived certificate, otherwise every
/// installed app loses the API at renewal. See docs/production_readiness_checklist.md.
void _applyCertPinning(Dio dio) {
  final pins = AppConfig.certFingerprints.toSet();

  dio.httpClientAdapter = IOHttpClientAdapter(
    createHttpClient: () {
      final client = HttpClient();
      // Still reject untrusted CAs unless they match a pin (rotation / custom CA).
      client.badCertificateCallback = (cert, host, port) {
        final fp =
            AppConfig.normalizeCertPin(sha256.convert(cert.der).toString());
        return pins.contains(fp);
      };
      return client;
    },
    validateCertificate: (cert, host, port) {
      if (cert == null) return false;
      final fp =
          AppConfig.normalizeCertPin(sha256.convert(cert.der).toString());
      final ok = pins.contains(fp);
      if (!ok) {
        debugPrint('[Security] TLS pin mismatch for $host ($fp)');
      }
      return ok;
    },
  );
}

// ── In-memory auth header cache ────────────────────────────────────────────

/// Mirrors the secure-storage values every request needs (access token,
/// company slug, Super Admin company filter) so requests do not each pay
/// 3–4 Keystore/Keychain reads. Anything that writes or deletes those keys
/// must call [invalidate] (AuthRepository and the company filter do).
class AuthHeaderCache {
  AuthHeaderCache._();

  static String? _accessToken;
  static String? _tenantSlug;
  static int? _companyFilterId;
  static bool _crossTenantAllowed = false;
  static bool _loaded = false;
  static int _generation = 0;
  static Future<void>? _loading;

  static Future<void> _ensureLoaded(FlutterSecureStorage storage) {
    if (_loaded) return Future<void>.value();
    return _loading ??= _load(storage, _generation);
  }

  static Future<void> _load(FlutterSecureStorage storage, int gen) async {
    try {
      final access = await storage.read(key: _accessTokenKey) ??
          await storage.read(key: _legacyAccessTokenKey);
      final session = await storage.read(key: _sessionKey);
      final filter = await storage.read(key: platformCompanyFilterStorageKey);
      if (gen != _generation) return; // invalidated while reading
      _accessToken = access;
      _tenantSlug = sessionTenantSlugFromJson(session);
      _companyFilterId = int.tryParse(filter ?? '');
      _loaded = true;
    } finally {
      if (gen == _generation) _loading = null;
    }
  }

  /// Forget cached values; the next request re-reads secure storage.
  static void invalidate() {
    _generation++;
    _loaded = false;
    _loading = null;
    _accessToken = null;
    _tenantSlug = null;
    _companyFilterId = null;
  }

  /// Set by AuthRepository from the signed-in session
  /// (`canCrossTenantVehicles`); false when signed out. Only such an account
  /// may send `X-Tenant-Id`. Not reset by [invalidate].
  static void setCrossTenantAllowed(bool allowed) {
    _crossTenantAllowed = allowed;
  }

  /// The refresh path already knows the new token.
  static void setAccessToken(String token) {
    _accessToken = token;
  }

  static Future<String?> accessToken(FlutterSecureStorage storage) async {
    await _ensureLoaded(storage);
    return _accessToken;
  }

  static Future<String?> tenantSlug(FlutterSecureStorage storage) async {
    await _ensureLoaded(storage);
    return _tenantSlug;
  }

  static Future<int?> companyFilterId(FlutterSecureStorage storage) async {
    await _ensureLoaded(storage);
    return _crossTenantAllowed ? _companyFilterId : null;
  }
}

/// Company slug from the persisted session JSON (null when absent/corrupt).
@visibleForTesting
String? sessionTenantSlugFromJson(String? raw) {
  if (raw == null || raw.isEmpty) return null;
  try {
    final map = jsonDecode(raw) as Map<String, dynamic>;
    final ctx = map['companyContext'];
    if (ctx is Map) {
      final slug = (ctx['slug'] ?? ctx['Slug'])?.toString().trim();
      if (slug != null && slug.isNotEmpty) return slug;
    }
    final top = (map['slug'] ?? map['Slug'])?.toString().trim();
    if (top != null && top.isNotEmpty) return top;
  } catch (_) {
    // Ignore corrupt session JSON — JWT still scopes the request.
  }
  return null;
}

// ── Retry interceptor ──────────────────────────────────────────────────────

/// Retries transport drops and 5xx — but only for requests that are safe to
/// repeat. A POST that reached the server before a 502 would otherwise be
/// applied twice (duplicate fuel logs / payments).
@visibleForTesting
bool isSafeToRetry(RequestOptions options) {
  if (options.extra['retryable'] == true) return true;
  final method = options.method.toUpperCase();
  if (method == 'GET' || method == 'HEAD' || method == 'OPTIONS') return true;
  final headers = options.headers.map(
    (k, v) => MapEntry(k.toLowerCase(), v),
  );
  final key = headers['idempotency-key']?.toString() ?? '';
  return key.isNotEmpty;
}

class _RetryInterceptor extends Interceptor {
  const _RetryInterceptor(this._dio);
  final Dio _dio;

  static const _maxRetries = 3;
  static const _delays = [500, 1000, 2000]; // ms per attempt

  static bool _shouldRetry(DioException e) {
    // Let the auth refresh interceptor handle 401
    if (e.response?.statusCode == 401) return false;
    // Don't retry client errors
    final status = e.response?.statusCode;
    if (status != null && status >= 400 && status < 500) return false;
    // Timeouts: another full wait (connect/receive) × retries makes cellular
    // login/dashboard feel hung before "Server is taking too long" appears.
    // Only retry clear transport drops and 5xx.
    if (e.type == DioExceptionType.connectionTimeout ||
        e.type == DioExceptionType.receiveTimeout ||
        e.type == DioExceptionType.sendTimeout) {
      return false;
    }
    return e.type == DioExceptionType.connectionError ||
        (status != null && status >= 500);
  }

  @override
  Future<void> onError(
      DioException err, ErrorInterceptorHandler handler) async {
    // Skip retry for auth endpoints to avoid refresh-token loops
    if (err.requestOptions.path.contains('/auth/')) {
      return handler.next(err);
    }

    // Avoid nested interceptor re-entry doubling retries; callers with their
    // own time budget (e.g. AI chat) opt out via `extra['noRetry']`.
    if (err.requestOptions.extra['isRetry'] == true ||
        err.requestOptions.extra['noRetry'] == true ||
        err.type == DioExceptionType.cancel ||
        !isSafeToRetry(err.requestOptions)) {
      return handler.next(err);
    }

    var attempt = err.requestOptions.extra['retryCount'] as int? ?? 0;
    var current = err;

    while (_shouldRetry(current) && attempt < _maxRetries) {
      await Future<void>.delayed(Duration(milliseconds: _delays[attempt]));
      attempt += 1;
      current.requestOptions.extra['retryCount'] = attempt;
      current.requestOptions.extra['isRetry'] = true;
      try {
        final response = await _dio.fetch<dynamic>(current.requestOptions);
        return handler.resolve(response);
      } on DioException catch (retryErr) {
        current = retryErr;
      }
    }

    handler.next(current);
  }
}

// ── Auth interceptors ──────────────────────────────────────────────────────

/// Endpoints the API serves anonymously. They must never carry a (possibly
/// stale) access token and a 401 from them is not a session problem.
/// `/auth/logout` and `/auth/me` are NOT here: logout revokes the session
/// named by the token, so it needs the Bearer.
const _anonymousAuthPaths = <String>{
  ApiEndpoints.staffLogin,
  ApiEndpoints.refreshToken,
  ApiEndpoints.driverLogin,
  ApiEndpoints.driverForgotPassword,
  ApiEndpoints.driverResetPassword,
};

@visibleForTesting
bool isAnonymousAuthRequest(RequestOptions options) =>
    _anonymousAuthPaths.contains(options.path);

/// Adds tenant + bearer headers from [AuthHeaderCache]. A plain (non-queued)
/// interceptor, so parallel requests are not serialised behind storage I/O.
class _AuthHeaderInterceptor extends Interceptor {
  _AuthHeaderInterceptor(this._storage, this._cancelTokens);

  final FlutterSecureStorage _storage;
  final Set<CancelToken> _cancelTokens;

  @override
  Future<void> onRequest(
    RequestOptions options,
    RequestInterceptorHandler handler,
  ) async {
    // Prefer the logged-in company's slug over a compile-time default so
    // Chand Travels never advertises Sheikh Travels' tenant slug.
    final sessionSlug = await AuthHeaderCache.tenantSlug(_storage);
    if (sessionSlug != null) {
      options.headers['X-Tenant-Slug'] = sessionSlug;
    } else if (!AppConfig.hasExplicitTenantSlug) {
      options.headers.remove('X-Tenant-Slug');
    }

    // Login, token refresh and password reset must never carry a stale
    // access token.
    if (isAnonymousAuthRequest(options)) {
      return handler.next(options);
    }

    final token = await AuthHeaderCache.accessToken(_storage);
    if (token != null) {
      options.headers['Authorization'] = 'Bearer $token';
      final cancelToken = options.cancelToken ?? CancelToken();
      options.cancelToken = cancelToken;
      _cancelTokens.add(cancelToken);
    }

    // Super Admin company filter → X-Tenant-Id.
    // Omit = JWT tenant only, except endpoints that opt in to all-companies
    // ([AllowCrossTenantBypass], e.g. GET /api/admin/vehicles).
    final companyId = await AuthHeaderCache.companyFilterId(_storage);
    if (companyId != null && companyId > 0) {
      options.headers['X-Tenant-Id'] = '$companyId';
    } else {
      options.headers.remove('X-Tenant-Id');
    }

    handler.next(options);
  }
}

/// Whether a failed refresh call means the refresh token itself was refused
/// (end the session) rather than a transport problem (keep the session —
/// drivers routinely lose signal and must not be signed out mid-trip).
@visibleForTesting
bool isRefreshRejection(Object error) {
  if (error is! DioException) return false;
  final status = error.response?.statusCode;
  return status == 400 || status == 401 || status == 403;
}

/// When a token refresh fails because the company is paused (HTTP 402 with a
/// company-pausing subscription code), returns that block so the caller can
/// raise the Account Paused notice and keep the session, rather than signing
/// the user out as "session expired". Returns null for any other failure.
@visibleForTesting
SubscriptionBlock? refreshPauseBlock(Object error) {
  if (error is! DioException) return null;
  final block = readSubscriptionBlock(
    error.response?.statusCode,
    error.response?.data,
  );
  return (block != null && block.pausesTheCompany) ? block : null;
}

/// Refreshes the access token once on 401 and replays the request.
/// Queued so concurrent 401s share one refresh instead of racing.
class _AuthRefreshInterceptor extends QueuedInterceptor {
  _AuthRefreshInterceptor(
    this._plain,
    this._storage,
    this._sessionInvalidation,
    this._cancelTokens,
    this._pauseNotifier,
  );

  final Dio _plain;
  final FlutterSecureStorage _storage;
  final SessionInvalidationNotifier _sessionInvalidation;
  final Set<CancelToken> _cancelTokens;
  final CompanyAccountPauseNotifier _pauseNotifier;

  @override
  void onResponse(
      Response<dynamic> response, ResponseInterceptorHandler handler) {
    final cancelToken = response.requestOptions.cancelToken;
    if (cancelToken != null) {
      _cancelTokens.remove(cancelToken);
    }
    handler.next(response);
  }

  @override
  Future<void> onError(
    DioException err,
    ErrorInterceptorHandler handler,
  ) async {
    final cancelToken = err.requestOptions.cancelToken;
    if (cancelToken != null) {
      _cancelTokens.remove(cancelToken);
    }

    if (err.response?.statusCode != 401 ||
        isAnonymousAuthRequest(err.requestOptions) ||
        err.requestOptions.extra['retriedAfterRefresh'] == true) {
      return handler.next(err);
    }

    final requestOptions = err.requestOptions;
    final sentAuth = requestOptions.headers['Authorization']?.toString();

    // Sent with no token (e.g. a late poll after sign-out): there is no
    // session to refresh or end, so do not start a second termination.
    if (sentAuth == null || sentAuth.isEmpty) {
      return handler.next(err);
    }

    // Another queued 401 may already have refreshed: replay with the newer
    // token instead of rotating the refresh token a second time.
    final current = await AuthHeaderCache.accessToken(_storage);
    if (current != null && sentAuth != 'Bearer $current') {
      return _replay(requestOptions, current, err, handler);
    }

    var refreshToken = await _storage.read(key: _refreshTokenKey);
    refreshToken ??= await _storage.read(key: _legacyRefreshTokenKey);
    if (refreshToken == null || refreshToken.isEmpty) {
      // Missing refresh credentials cannot restore this session.
      await _invalidateSession(SessionTerminationReason.expiredToken);
      return handler.next(err);
    }

    final String? newToken;
    final String? newRefresh;
    try {
      final res = await _plain.post<Map<String, dynamic>>(
        ApiEndpoints.refreshToken,
        data: {'refreshToken': refreshToken},
        options: Options(headers: {
          'Authorization': null,
          if (requestOptions.headers['X-Tenant-Slug'] != null)
            'X-Tenant-Slug': requestOptions.headers['X-Tenant-Slug'],
        }),
      );
      final data = res.data?['data'] as Map<String, dynamic>?;
      newToken = data?['accessToken'] as String?;
      newRefresh = data?['refreshToken'] as String?;
    } catch (refreshErr) {
      // A suspended / billing-blocked company answers the refresh with a 402
      // pause code. That is not a dead session — keep it and raise the
      // Account Paused notice so the router shows that screen instead of
      // signing the user out as "session expired".
      final pauseBlock = refreshPauseBlock(refreshErr);
      if (pauseBlock != null) {
        _pauseNotifier.pause(pauseBlock);
        return handler.next(err);
      }
      if (isRefreshRejection(refreshErr)) {
        await _invalidateSession(SessionTerminationReason.refreshRejected);
      }
      // Network drop / timeout / 5xx during refresh: keep the session and
      // surface the original 401; the next request tries again.
      return handler.next(err);
    }

    if (newToken == null || newToken.isEmpty) {
      await _invalidateSession(SessionTerminationReason.refreshRejected);
      return handler.next(err);
    }

    await _storage.write(key: _accessTokenKey, value: newToken);
    if (newRefresh != null && newRefresh.isNotEmpty) {
      await _storage.write(key: _refreshTokenKey, value: newRefresh);
    }
    AuthHeaderCache.setAccessToken(newToken);
    return _replay(requestOptions, newToken, err, handler);
  }

  Future<void> _replay(
    RequestOptions options,
    String token,
    DioException original,
    ErrorInterceptorHandler handler,
  ) async {
    options.headers['Authorization'] = 'Bearer $token';
    options.extra['retriedAfterRefresh'] = true;
    try {
      final retried = await _plain.fetch<dynamic>(options);
      return handler.resolve(retried);
    } on DioException catch (e) {
      return handler.next(e);
    } catch (_) {
      return handler.next(original);
    }
  }

  Future<void> _invalidateSession(SessionTerminationReason reason) async {
    final shouldProceed = _sessionInvalidation.requestTermination(reason);
    if (!shouldProceed) return;

    for (final token in _cancelTokens) {
      if (!token.isCancelled) {
        token.cancel('Session terminated');
      }
    }
    _cancelTokens.clear();

    await _storage.deleteAll();
    AuthHeaderCache.invalidate();
  }
}

// ── Error formatting ───────────────────────────────────────────────────────

/// Legacy helper kept for existing screen code.
/// Prefer [ErrorHandler.message] for new code.
String formatDioError(Object e) => ErrorHandler.message(e);

/// Converts any caught exception to a typed [AppException].
AppException toAppException(Object e) {
  if (e is AppException) return e;
  if (e is DioException) return ErrorHandler.fromDio(e);
  return UnknownException(e.toString());
}
