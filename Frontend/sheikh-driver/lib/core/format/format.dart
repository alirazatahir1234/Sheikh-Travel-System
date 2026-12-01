import 'package:flutter/widgets.dart';
import 'package:intl/intl.dart';

import '../../l10n/generated/app_localizations.dart';

/// The app's strings when localizations are installed (null in bare tests).
AppLocalizations? l10nOf(BuildContext context) =>
    Localizations.of<AppLocalizations>(context, AppLocalizations);

/// PKR amount for cards and rows: `PKR 950`, `PKR 12,500`, `PKR 1.2M`.
String formatPkr(num value) {
  final v = value.toDouble();
  if (v >= 1000000) return 'PKR ${(v / 1000000).toStringAsFixed(1)}M';
  if (v >= 1000) return 'PKR ${NumberFormat('#,##0').format(v.round())}';
  return 'PKR ${v.toStringAsFixed(0)}';
}

/// `just now` / `5 min ago` / `3 h ago` / `2 d ago`, then a date after a
/// week ([olderFormat], default `dd MMM`). Always measured and printed in
/// the phone's local time. Pass [l10n] where a BuildContext is available.
String formatRelativeTime(
  DateTime at, {
  DateTime? now,
  AppLocalizations? l10n,
  DateFormat? olderFormat,
}) {
  final local = at.toLocal();
  var diff = (now ?? DateTime.now()).toLocal().difference(local);
  if (diff.isNegative) diff = Duration.zero;
  if (diff.inMinutes < 1) return l10n?.relativeJustNow ?? 'just now';
  if (diff.inHours < 1) {
    return l10n?.relativeMinutesAgo(diff.inMinutes) ??
        '${diff.inMinutes} min ago';
  }
  if (diff.inDays < 1) {
    return l10n?.relativeHoursAgo(diff.inHours) ?? '${diff.inHours} h ago';
  }
  if (diff.inDays < 7) {
    return l10n?.relativeDaysAgo(diff.inDays) ?? '${diff.inDays} d ago';
  }
  return (olderFormat ?? DateFormat('dd MMM')).format(local);
}
