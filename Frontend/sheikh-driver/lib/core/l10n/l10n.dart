import 'package:flutter/widgets.dart';

import '../../l10n/generated/app_localizations.dart';

export '../../l10n/generated/app_localizations.dart';

extension L10nContext on BuildContext {
  /// Strings for the current locale. Also makes the widget rebuild when the
  /// language changes. Falls back to [L10n.current] where no Localizations
  /// are installed (bare widget tests).
  AppLocalizations get l10n =>
      Localizations.of<AppLocalizations>(this, AppLocalizations) ??
      L10n.current;
}

/// Strings for code that has no BuildContext (data-layer labels, error
/// messages, initState). Kept in step with the app locale by the root widget.
class L10n {
  L10n._();

  static AppLocalizations _current = lookupAppLocalizations(const Locale('en'));

  static AppLocalizations get current => _current;

  static void setLocale(Locale locale) {
    _current = lookupAppLocalizations(locale);
  }
}
