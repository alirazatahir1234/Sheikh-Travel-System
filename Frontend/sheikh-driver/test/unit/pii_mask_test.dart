import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/security/pii_mask.dart';

void main() {
  group('maskTail (M058 IMEI, M059 CNIC)', () {
    test('keeps only the last 4 and hides the length', () {
      expect(maskTail('352094081234567'), '•••• 4567');
      expect(maskTail('4210112345671'), '•••• 5671');
    });

    test('a short value is fully masked', () {
      expect(maskTail('123'), '••••');
      expect(maskTail('1234'), '••••');
    });

    test('empty or null is an em dash, not bullets', () {
      expect(maskTail(null), '—');
      expect(maskTail(''), '—');
      expect(maskTail('   '), '—');
    });
  });
}
