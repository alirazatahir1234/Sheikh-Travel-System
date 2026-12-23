import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/ops_trips/domain/client_link.dart';

void main() {
  test('a relative link belongs to the API address', () {
    expect(
      clientLinkUrl('/t/abc', origin: 'https://api.example.com/'),
      'https://api.example.com/t/abc',
    );
    expect(clientLinkUrl('https://x.test/t/abc', origin: 'https://y.test'),
        'https://x.test/t/abc');
  });

  test('a listed link without a path cannot be shown again', () {
    final link = ClientLink.fromListJson(const {
      'id': 5,
      'publicPath': null,
      'expiresAt': '2026-12-26T10:00:00',
    });
    expect(link.id, 5);
    expect(link.url, isNull);
    expect(link.expiresAt!.isUtc, isTrue);
  });

  test('the create reply uses linkId and publicUrl', () {
    final link = ClientLink.fromCreatedJson(const {
      'linkId': 8,
      'token': 'abc',
      'publicUrl': '/t/abc',
      'expiresAt': '2026-12-26T10:00:00Z',
    });
    expect(link.id, 8);
    expect(link.url, endsWith('/t/abc'));
  });
}
