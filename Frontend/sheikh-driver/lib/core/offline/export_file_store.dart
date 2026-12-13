import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:path_provider/path_provider.dart';

/// Temporary files handed to the share sheet (GPX / KML / CSV trails). They
/// hold exact coordinates, including customer pickup and drop points, so
/// each one is deleted right after sharing, and sign-out wipes the folder
/// together with share_plus's own cached copy.
class ExportFileStore {
  ExportFileStore._();

  static const _subdir = 'sg_exports';

  /// share_plus copies shared files into `<cache>/share_plus` on Android.
  static const _sharePlusCache = 'share_plus';

  @visibleForTesting
  static Future<Directory> Function() tempRoot = getTemporaryDirectory;

  /// Writes [content] to a temp file, runs [use] (e.g. the share sheet) and
  /// deletes the file afterwards, also when [use] throws.
  static Future<T> withTempFile<T>(
    String filename,
    String content,
    Future<T> Function(File file) use,
  ) async {
    final root = await tempRoot();
    final dir = Directory('${root.path}${Platform.pathSeparator}$_subdir');
    await dir.create(recursive: true);
    final file = File('${dir.path}${Platform.pathSeparator}$filename');
    await file.writeAsString(content, flush: true);
    try {
      return await use(file);
    } finally {
      try {
        if (await file.exists()) await file.delete();
      } catch (e) {
        debugPrint('[Export] Could not delete ${file.path}: $e');
      }
    }
  }

  /// Binary variant of [withTempFile] (PDF and other non-text exports).
  static Future<T> withTempBytes<T>(
    String filename,
    List<int> bytes,
    Future<T> Function(File file) use,
  ) async {
    final root = await tempRoot();
    final dir = Directory('${root.path}${Platform.pathSeparator}$_subdir');
    await dir.create(recursive: true);
    final file = File('${dir.path}${Platform.pathSeparator}$filename');
    await file.writeAsBytes(bytes, flush: true);
    try {
      return await use(file);
    } finally {
      try {
        if (await file.exists()) await file.delete();
      } catch (e) {
        debugPrint('[Export] Could not delete ${file.path}: $e');
      }
    }
  }

  /// Sign-out: removes every export and share_plus's cached copies.
  static Future<void> clearAll() async {
    final root = await tempRoot();
    for (final name in const [_subdir, _sharePlusCache]) {
      final dir = Directory('${root.path}${Platform.pathSeparator}$name');
      try {
        if (await dir.exists()) await dir.delete(recursive: true);
      } catch (e) {
        debugPrint('[Export] Clear of $name failed: $e');
      }
    }
  }
}
