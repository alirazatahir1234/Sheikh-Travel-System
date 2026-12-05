import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/data/session_scope.dart';

/// Low #17: a vehicle or driver detail reopened later is fetched again; it
/// does not show the first snapshot of the session.
void main() {
  late int fetches;
  final session = StateProvider<String?>((_) => '1:7');
  final detail = FutureProvider.autoDispose.family<int, int>((ref, id) async {
    if (ref.keepAliveForSessionFor(kDetailCacheTtl) == null) return -1;
    return ++fetches;
  });

  ProviderContainer container() => ProviderContainer(overrides: [
        sessionScopeKeyProvider.overrideWith((ref) => ref.watch(session)),
      ]);

  setUp(() => fetches = 0);

  testWidgets('reopened within the TTL: served from cache', (tester) async {
    final c = container();
    final sub = c.listen(detail(5), (_, __) {});
    expect(await c.read(detail(5).future), 1);
    sub.close();

    await tester.pump(const Duration(minutes: 1));
    expect(await c.read(detail(5).future), 1);
    expect(fetches, 1);
    c.dispose(); // cancels the pending TTL timer
  });

  testWidgets('reopened after the TTL: fetched again', (tester) async {
    final c = container();
    final sub = c.listen(detail(5), (_, __) {});
    expect(await c.read(detail(5).future), 1);
    sub.close();

    await tester.pump(kDetailCacheTtl + const Duration(seconds: 1));
    final again = c.listen(detail(5), (_, __) {});
    expect(await c.read(detail(5).future), 2);
    again.close();
    c.dispose();
  });

  testWidgets('sign-out still drops it at once', (tester) async {
    final c = container();
    final sub = c.listen(detail(5), (_, __) {});
    expect(await c.read(detail(5).future), 1);

    c.read(session.notifier).state = null;
    await tester.pump(const Duration(milliseconds: 1));
    expect(await c.read(detail(5).future), -1);
    sub.close();
    // Let Riverpod run its scheduled refresh/disposal task.
    await tester.pump(const Duration(milliseconds: 1));
    c.dispose();
  });
}
