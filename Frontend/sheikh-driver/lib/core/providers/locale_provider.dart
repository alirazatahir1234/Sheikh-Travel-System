import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'theme_provider.dart';

const localePrefsKey = 'appLocale';
const biometricLockPrefsKey = 'biometricLockEnabled';
const rememberMePrefsKey = 'authRememberMe';

/// Last company code a driver signed in with. Only pre-fills the company-code
/// field after the server asks for it; never sent on its own.
const lastDriverCompanyCodePrefsKey = 'driverLastCompanyCode';

/// Arabic is hidden until the UI is fully translated (about 95% of screens
/// were hard-coded English, so Arabic users got RTL layout with English
/// text). Build with `--dart-define=ENABLE_ARABIC=true` to test it.
const bool kArabicEnabled =
    bool.fromEnvironment('ENABLE_ARABIC', defaultValue: false);

/// Maps a stored/selected code to a supported one.
String normalizeLocaleCode(String? code) => switch (code) {
      'ur' => 'ur',
      'ar' when kArabicEnabled => 'ar',
      _ => 'en',
    };

final localeCodeProvider = StateProvider<String>((ref) => 'en');

final appLocaleProvider = Provider<Locale>((ref) {
  final code = ref.watch(localeCodeProvider);
  return Locale(normalizeLocaleCode(code));
});

final biometricLockEnabledProvider = StateProvider<bool>((ref) => false);

/// When true, the user may use the app. Cleared on background when biometric lock is on.
/// main() starts it as `!biometricLock`, so a cold start with the lock on is
/// locked from the first frame.
final appUnlockedProvider = StateProvider<bool>((ref) => true);

/// Cold start, once the session restore finished: locked only when the lock
/// is on and a session was restored. With no session the login screen must
/// not stay covered (and a typed login must not be locked right away).
bool coldStartUnlocked({
  required bool biometricLock,
  required bool hasSession,
}) =>
    !(biometricLock && hasSession);

Future<void> setAppLocale(WidgetRef ref, String code) async {
  final normalized = normalizeLocaleCode(code);
  ref.read(localeCodeProvider.notifier).state = normalized;
  await ref.read(prefsBoxProvider).put(localePrefsKey, normalized);
}

Future<void> setBiometricLockEnabled(WidgetRef ref, bool enabled) async {
  ref.read(biometricLockEnabledProvider.notifier).state = enabled;
  await ref.read(prefsBoxProvider).put(biometricLockPrefsKey, enabled);
  if (enabled) {
    ref.read(appUnlockedProvider.notifier).state = true;
  }
}
