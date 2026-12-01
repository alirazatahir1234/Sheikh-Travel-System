import 'dart:async';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:hive/hive.dart';

/// Login reads the prefs box the same way the app does after Hive.openBox.
Future<void> testExecutable(FutureOr<void> Function() testMain) async {
  TestWidgetsFlutterBinding.ensureInitialized();
  final prefsDir = Directory.systemTemp.createTempSync('sg-driver-prefs');
  Hive.init(prefsDir.path);
  await Hive.openBox<dynamic>('prefs');
  await testMain();
}
