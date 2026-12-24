import 'l10n.dart';

/// Ages and spans in plain words, in the app language. Used by the owner
/// screens; `formatRelativeAge` stays for the older English-only screens.

/// "just now", "10 seconds ago", "5 min ago", "3 hours ago", "2 days ago".
/// Empty for null. A time in the future (phone clock behind) is "just now".
String agoText(AppLocalizations l10n, DateTime? time, {DateTime? now}) {
  if (time == null) return '';
  final d = (now ?? DateTime.now()).difference(time);
  if (d.inSeconds < 5) return l10n.owJustNow;
  if (d.inSeconds < 60) return l10n.owSecondsAgo(d.inSeconds);
  if (d.inMinutes < 60) return l10n.owMinutesAgo(d.inMinutes);
  if (d.inHours < 24) return l10n.owHoursAgo(d.inHours);
  return l10n.owDaysAgo(d.inDays);
}

/// "25 min", "3 hours", "2 days", for "No signal for 3 hours".
String spanText(AppLocalizations l10n, Duration d) {
  if (d.inMinutes < 60) return l10n.owSpanMinutes(d.inMinutes.clamp(1, 59));
  if (d.inHours < 24) return l10n.owSpanHours(d.inHours);
  return l10n.owSpanDays(d.inDays);
}

/// Whole calendar days from today to [date] in local time; negative when past.
int daysUntil(DateTime date, {DateTime? now}) {
  final n = (now ?? DateTime.now()).toLocal();
  final d = date.isUtc && (date.hour != 0 || date.minute != 0)
      ? date.toLocal()
      : date;
  return DateTime.utc(d.year, d.month, d.day)
      .difference(DateTime.utc(n.year, n.month, n.day))
      .inDays;
}

/// Closes [s] off (U+2068, U+2069) from the Urdu or Arabic text around it.
/// Without that the "3" of "3 hours ago" jumps over to a Latin plate or name
/// that stands before it.
String setApart(AppLocalizations l10n, String s) =>
    l10n.localeName.startsWith('en') ? s : '\u2068$s\u2069';

/// "ABC-101, Main yard, 2 min ago", leaving out what is empty. Urdu and Arabic
/// have their own comma.
String joinParts(AppLocalizations l10n, Iterable<String?> parts) {
  final said = [
    for (final p in parts)
      if (p != null && p.trim().isNotEmpty) p,
  ];
  if (l10n.localeName.startsWith('en')) return said.join(', ');
  return said.length < 2
      ? said.join()
      : said.map((p) => setApart(l10n, p)).join('\u060C ');
}
