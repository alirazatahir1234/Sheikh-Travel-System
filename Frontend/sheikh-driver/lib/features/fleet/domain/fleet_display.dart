import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Wall clock for "12s ago" / "6m ago" labels on Fleet screens. Without it
/// those labels froze at the value of the last rebuild.
final fleetClockProvider = StreamProvider.autoDispose<DateTime>((ref) async* {
  yield DateTime.now();
  yield* Stream<DateTime>.periodic(
    const Duration(seconds: 15),
    (_) => DateTime.now(),
  );
});

/// Drops repeated parts from a reverse-geocoded line, e.g.
/// `Pasrur, Pasrur, Punjab, Pakistan` → `Pasrur, Punjab, Pakistan`. Parts are
/// compared case- and accent-insensitively (`Pasrūr` == `Pasrur`); the first
/// spelling is kept. Blank input returns null.
String? cleanAddressLine(String? raw) {
  final text = raw?.trim() ?? '';
  if (text.isEmpty) return null;
  String fold(String s) => s
      .toLowerCase()
      .replaceAll(RegExp('[āáàâä]'), 'a')
      .replaceAll(RegExp('[ūúùûü]'), 'u')
      .replaceAll(RegExp('[īíìîï]'), 'i')
      .replaceAll(RegExp('[ōóòôö]'), 'o')
      .replaceAll(RegExp('[ēéèêë]'), 'e')
      .replaceAll(RegExp(r'\s+'), ' ')
      .trim();
  final seen = <String>{};
  final parts = <String>[];
  for (final part in text.split(',')) {
    final p = part.trim();
    if (p.isEmpty) continue;
    if (seen.add(fold(p))) parts.add(p);
  }
  return parts.isEmpty ? null : parts.join(', ');
}
