import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';
import 'package:sheikh_go_driver/core/l10n/l10n.dart';

/// Phones and text sizes every owner screen must fit. Heights are what is
/// left after the status bar (24) and a 3-button bar (48).
class PhoneCase {
  const PhoneCase(this.name, this.size, this.scale, this.locale);

  final String name;
  final Size size;
  final double scale;
  final Locale locale;

  @override
  String toString() => name;
}

const _tiny = Size(320, 568);
const _small = Size(360, 640);

const phoneCases = [
  PhoneCase('320x568 en 100%', _tiny, 1, Locale('en')),
  PhoneCase('320x568 en 130%', _tiny, 1.3, Locale('en')),
  PhoneCase('320x568 ur 130%', _tiny, 1.3, Locale('ur')),
  PhoneCase('360x640 en 100%', _small, 1, Locale('en')),
  PhoneCase('360x640 en 130%', _small, 1.3, Locale('en')),
  PhoneCase('360x640 ur 100%', _small, 1, Locale('ur')),
  PhoneCase('360x640 ar 130%', _small, 1.3, Locale('ar')),
];

/// The app's own font; the default test font is far wider than the real one.
/// It has no Urdu or Arabic letters, so for those languages the tests only
/// catch gross overflow; the emulator check covers the real height.
Future<void> loadAppFont() async {
  final loader = FontLoader('PlusJakartaSans')
    ..addFont(rootBundle.load('assets/fonts/PlusJakartaSans-Variable.ttf'));
  await loader.load();
}

/// Shows [screen] on [phone] inside a router, with any other route as a blank
/// page. The last opened location is in the returned list.
Future<List<String>> pumpPhone(
  WidgetTester tester,
  Widget screen, {
  PhoneCase phone = const PhoneCase('360', _small, 1, Locale('en')),
  List<Override> overrides = const [],
  Brightness brightness = Brightness.light,
  bool shellBar = true,
  String location = '/',
}) async {
  tester.view.devicePixelRatio = 1;
  tester.view.physicalSize = phone.size;
  tester.view.viewPadding = const FakeViewPadding(top: 24, bottom: 48);
  tester.view.padding = const FakeViewPadding(top: 24, bottom: 48);
  tester.platformDispatcher.textScaleFactorTestValue = phone.scale;
  addTearDown(tester.view.reset);
  addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
  L10n.setLocale(phone.locale);
  addTearDown(() => L10n.setLocale(const Locale('en')));

  final opened = <String>[];
  final router = GoRouter(
    initialLocation: location,
    routes: [
      GoRoute(
        path: '/',
        // Same place as in the app: above a 56 dp bottom bar.
        builder: (_, __) => shellBar
            ? Scaffold(
                body: screen,
                bottomNavigationBar:
                    const SafeArea(child: SizedBox(height: 56)),
              )
            : screen,
      ),
    ],
    errorBuilder: (_, state) {
      final to = state.uri.toString();
      if (opened.isEmpty || opened.last != to) opened.add(to);
      return const Scaffold(body: SizedBox());
    },
  );
  addTearDown(router.dispose);
  await tester.pumpWidget(
    ProviderScope(
      overrides: overrides,
      child: MaterialApp.router(
        debugShowCheckedModeBanner: false,
        theme: brightness == Brightness.dark ? AppTheme.dark : AppTheme.light,
        locale: phone.locale,
        supportedLocales: AppLocalizations.supportedLocales,
        localizationsDelegates: AppLocalizations.localizationsDelegates,
        routerConfig: router,
      ),
    ),
  );
  await tester.pump();
  await tester.pump(const Duration(milliseconds: 300));
  return opened;
}

/// Everything wrong with what is on screen now: text cut with "…", text
/// taller than its box, words split over two lines, small touch targets.
List<String> layoutProblems(WidgetTester tester) {
  final out = <String>[];
  for (final p in tester.renderObjectList<RenderParagraph>(
    find.byType(RichText),
  )) {
    final text = p.text.toPlainText();
    // Icons are drawn as text in a private font range.
    if (text.trim().isEmpty || text.runes.every((r) => r >= 0xE000)) continue;
    if (!p.hasSize) continue;
    if (p.didExceedMaxLines) out.add('cut with dots: "$text"');
    final needed = p.getMaxIntrinsicHeight(p.size.width);
    if (needed > p.size.height + 1) {
      out.add('taller than its box ($needed > ${p.size.height}): "$text"');
    }
    for (final m in RegExp(r'\S{2,}').allMatches(text)) {
      final tops = <int>{};
      for (final b in p.getBoxesForSelection(
        TextSelection(baseOffset: m.start, extentOffset: m.end),
      )) {
        tops.add((b.top / 4).round());
      }
      final word = m.group(0)!;
      // A line break after a hyphen (ABC-/101) is reported too.
      if (tops.length > 1 && RegExp(r'^[\x20-\x7E]+$').hasMatch(word)) {
        out.add('word split over lines: "$word" in "$text"');
      }
    }
  }
  final width = tester.view.physicalSize.width;
  for (final e in find.byType(InkWell).evaluate()) {
    final ink = e.widget as InkWell;
    if (ink.onTap == null) continue;
    final box = e.renderObject! as RenderBox;
    if (!box.hasSize) continue;
    if (box.size.height < 47.5 || box.size.width < 47.5) {
      out.add('small button ${box.size}: ${_labelOf(e)}');
    }
    final left = box.localToGlobal(Offset.zero).dx;
    if (left < -0.5 || left + box.size.width > width + 0.5) {
      out.add('off the side: ${_labelOf(e)}');
    }
  }
  return out;
}

String _labelOf(Element e) {
  final words = <String>[];
  void visit(Element c) {
    final w = c.widget;
    if (w is Text && w.data != null) words.add(w.data!);
    if (w is Icon) words.add('${w.icon}');
    c.visitChildren(visit);
  }

  e.visitChildren(visit);
  return words.join(' / ');
}

/// Scrolls through the page and checks every part of it.
Future<void> expectFits(WidgetTester tester, {String reason = ''}) async {
  final problems = <String>{};
  final list = find.byType(Scrollable).hitTestable();
  for (var i = 0; i < 40; i++) {
    final error = tester.takeException();
    if (error != null) problems.add('$error'.split('\n').first);
    problems.addAll(layoutProblems(tester));
    if (list.evaluate().isEmpty) break;
    final pos = tester
        .stateList<ScrollableState>(find.byType(Scrollable))
        .where((s) => s.position.axis == Axis.vertical && s.position.hasPixels)
        .firstOrNull
        ?.position;
    if (pos == null || pos.pixels >= pos.maxScrollExtent) break;
    pos.jumpTo((pos.pixels + 250).clamp(0, pos.maxScrollExtent));
    await tester.pump(const Duration(milliseconds: 50));
  }
  expect(problems, isEmpty, reason: reason);
}
