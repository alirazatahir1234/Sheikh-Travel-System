import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/offline/export_file_store.dart';

/// Low #19: exported trails (exact coordinates) stayed in the temp folder
/// after sharing and survived sign-out.
void main() {
  late Directory root;

  setUp(() {
    root = Directory.systemTemp.createTempSync('sg-export-test');
    ExportFileStore.tempRoot = () async => root;
  });

  tearDown(() {
    if (root.existsSync()) root.deleteSync(recursive: true);
  });

  test('the file exists while sharing and is deleted afterwards', () async {
    late File seen;
    await ExportFileStore.withTempFile('trail.gpx', '<gpx/>', (file) async {
      seen = file;
      expect(await file.readAsString(), '<gpx/>');
    });
    expect(seen.existsSync(), isFalse);
  });

  test('the file is deleted even when sharing fails', () async {
    late File seen;
    await expectLater(
      ExportFileStore.withTempFile('trail.csv', 'lat,lng', (file) async {
        seen = file;
        throw StateError('share sheet unavailable');
      }),
      throwsStateError,
    );
    expect(seen.existsSync(), isFalse);
  });

  test('sign-out wipes exports and share_plus cached copies', () async {
    final exports = Directory('${root.path}/sg_exports')..createSync();
    File('${exports.path}/left.kml').writeAsStringSync('x');
    final shareCache = Directory('${root.path}/share_plus')..createSync();
    File('${shareCache.path}/trail.gpx').writeAsStringSync('x');
    final other = File('${root.path}/unrelated.txt')..writeAsStringSync('keep');

    await ExportFileStore.clearAll();

    expect(exports.existsSync(), isFalse);
    expect(shareCache.existsSync(), isFalse);
    expect(other.existsSync(), isTrue);
  });
}
