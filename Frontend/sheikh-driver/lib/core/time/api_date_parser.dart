/// Parses an API timestamp into a UTC [DateTime].
///
/// Backend SQL Server `DATETIME2` values are stored in UTC, but endpoints that
/// omit `DateTimeKind.Utc` serialize ISO-8601 strings without a trailing `Z` or
/// offset (e.g. `2026-12-06T10:29:00`). Dart's `DateTime.tryParse` interprets
/// timezone-less timestamps as local time, which shifts relative ages by the
/// device's UTC offset (e.g. +5h in PKT). Treating bare date-time strings as UTC
/// keeps freshness labels and online/offline checks accurate.
DateTime? parseApiUtcDate(Object? raw) {
  if (raw == null) return null;
  if (raw is DateTime) return raw.isUtc ? raw : raw.toUtc();
  final text = raw.toString().trim();
  if (text.isEmpty) return null;

  final hasTime = text.contains('T') || text.contains(' ');
  if (hasTime && !_tzSuffixPattern.hasMatch(text)) {
    final utcParsed = DateTime.tryParse('${text}Z');
    if (utcParsed != null) return utcParsed;
  }

  final parsed = DateTime.tryParse(text);
  if (parsed == null) return null;
  return parsed.isUtc ? parsed : (hasTime ? parsed.toUtc() : parsed);
}

final RegExp _tzSuffixPattern = RegExp(r'(?:[zZ]|[+-]\d{2}:?\d{2})$');
