import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';

void main() {
  // google_fonts was removed (Low #25); the bundled family must still apply.
  for (final entry
      in {'light': AppTheme.light, 'dark': AppTheme.dark}.entries) {
    test('${entry.key} theme uses the bundled PlusJakartaSans font', () {
      final t = entry.value.textTheme;
      for (final style in [
        t.displaySmall,
        t.titleLarge,
        t.titleMedium,
        t.bodyLarge,
        t.bodyMedium,
        t.labelLarge,
      ]) {
        expect(style?.fontFamily, 'PlusJakartaSans');
      }
    });
  }
}
