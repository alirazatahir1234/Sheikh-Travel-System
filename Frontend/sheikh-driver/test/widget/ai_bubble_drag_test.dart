import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive/hive.dart';
import 'package:sheikh_go_driver/core/providers/theme_provider.dart';
import 'package:sheikh_go_driver/features/ai/presentation/widgets/ai_assistant_fab.dart';

/// In-memory stand-in for the Hive prefs box. A real Hive write never
/// finishes under the test's fake clock, and every later Hive call then
/// queues behind it — which hung the next test in this file.
class _MemoryBox implements Box<dynamic> {
  final store = <dynamic, dynamic>{};

  @override
  dynamic get(dynamic key, {dynamic defaultValue}) =>
      store.containsKey(key) ? store[key] : defaultValue;

  @override
  Future<void> put(dynamic key, dynamic value) async => store[key] = value;

  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}

void main() {
  late _MemoryBox prefs;

  setUp(() => prefs = _MemoryBox());

  Widget app(Widget background) => ProviderScope(
        overrides: [prefsBoxProvider.overrideWithValue(prefs)],
        child: MaterialApp(
          home: Scaffold(
            body: Stack(
              children: [
                Positioned.fill(child: background),
                const Positioned.fill(child: DraggableAiAssistantBubble()),
              ],
            ),
          ),
        ),
      );

  Future<void> pumpBubble(WidgetTester tester) async {
    tester.view.physicalSize = const Size(400, 800);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(app(const ColoredBox(color: Colors.white)));
    await tester.pump(const Duration(milliseconds: 300));
  }

  testWidgets('starts bottom-right', (tester) async {
    await pumpBubble(tester);
    final c = tester.getCenter(find.byType(AiAssistantFab));
    expect(c.dx, greaterThan(300));
    expect(c.dy, greaterThan(650));
  });

  testWidgets('drag to the left snaps to the left edge and is remembered',
      (tester) async {
    await pumpBubble(tester);
    await tester.drag(find.byType(AiAssistantFab), const Offset(-260, -300));
    // One frame starts the snap animation, the next shows where it ends.
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));

    final c = tester.getCenter(find.byType(AiAssistantFab));
    expect(c.dx, lessThan(100), reason: 'snapped to the left side');
    expect(c.dy, lessThan(500), reason: 'kept the dropped height');

    final saved = prefs.get(AiBubblePosition.prefsKey);
    expect(AiBubblePosition.fromPrefs(saved).left, isTrue);

    // A fresh bubble (e.g. after restart) comes back where it was left.
    await tester.pumpWidget(const SizedBox());
    await pumpBubble(tester);
    expect(tester.getCenter(find.byType(AiAssistantFab)).dx, lessThan(100));
  });

  testWidgets('the space around the bubble still takes taps', (tester) async {
    var tapped = false;
    tester.view.physicalSize = const Size(400, 800);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(
      app(
        GestureDetector(
          behavior: HitTestBehavior.opaque,
          onTap: () => tapped = true,
        ),
      ),
    );
    await tester.pump(const Duration(milliseconds: 300));
    await tester.tapAt(const Offset(200, 300));
    expect(tapped, isTrue);
  });
}
