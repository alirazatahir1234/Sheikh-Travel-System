import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';
import 'package:sheikh_go_driver/core/l10n/l10n.dart';
import 'package:sheikh_go_driver/core/l10n/ui_text.dart';
import 'package:sheikh_go_driver/core/providers/locale_provider.dart';
import 'package:sheikh_go_driver/shared/widgets/sg_ui.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_ar.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_en.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_ur.dart';

/// Low #29: every visible string comes from the ARB files, in English and
/// Urdu. New hard-coded `Text('…')` literals fail this test.

/// Legal text stays English by decision (a person must translate it).
const _allowed = <String>{
  'lib/features/legal/presentation/legal_document_screen.dart',
};

/// Changed on open branches (High fixes, the AI/rebrand work in progress):
/// their strings move after those land. This list may only shrink.
const _pending = <String>{
  'lib/features/ai/presentation/ai_assistant_chat_screen.dart',
  'lib/features/ai/presentation/widgets/ai_chat_bubble.dart',
  'lib/features/trips/presentation/trip_detail_screen.dart',
  'lib/features/auth/presentation/login_screen.dart',
  'lib/features/compliance/presentation/compliance_list_screen.dart',
  // Command Center approvals inbox + immobilise dialog (feat/gps-command-center).
  'lib/features/fleet/presentation/command_approvals_screen.dart',
  'lib/features/fleet/presentation/immobilise_confirm_dialog.dart',
  'lib/features/fleet/presentation/vehicle_commands_sheet.dart',
  'lib/features/fleet/presentation/vehicle_detail_screen.dart',
  'lib/features/fleet/presentation/widgets/vehicle_alerts_tab.dart',
  'lib/features/fleet/presentation/widgets/vehicle_live_map_sheet.dart',
  'lib/features/gps/presentation/live_map_screen.dart',
  'lib/features/gps_operator/presentation/parking_screen.dart',
  // Work order stage buttons, stage-gate dialog and Report a problem
  // (feat/maintenance-redesign).
  'lib/features/maintenance/presentation/maintenance_detail_screens.dart',
  'lib/features/maintenance/presentation/report_issue_screen.dart',
  'lib/features/maintenance/presentation/stage_gate_dialog.dart',
  'lib/features/navigation/presentation/trip_navigation_screen.dart',
  'lib/features/offline/presentation/offline_queue_screen.dart',
  'lib/features/payments/presentation/collect_payment_screen.dart',
  // Safety & fatigue dashboard (feat/ai-assistant-redesign).
  'lib/features/safety/presentation/safety_dashboard_screen.dart',
  'lib/features/staff_fuel/presentation/staff_fuel_list_screen.dart',
  'lib/features/subscription/presentation/account_paused_screen.dart',
};

/// Words that read the same in every language: acronyms, brands, units.
final _universal = RegExp(r'\b([A-Z]{2,5}|L|x|km|km/h|km/L|SheikhGo)\b');

Map<String, String> _arb(String lang) {
  final raw = File('lib/l10n/app_$lang.arb').readAsStringSync();
  final out = <String, String>{};
  for (final m in RegExp(r'^\s*"([A-Za-z]\w*)":\s*"((?:[^"\\]|\\.)*)"',
          multiLine: true)
      .allMatches(raw)) {
    out[m.group(1)!] = m.group(2)!;
  }
  return out;
}

/// The literal text of the string starting at [i] (a quote), without its
/// `${...}` / `$name` interpolations. Handles quotes nested inside `${}`.
String _literalText(String src, int i) {
  final quote = src[i];
  final out = StringBuffer();
  var j = i + 1;
  while (j < src.length && src[j] != quote) {
    final ch = src[j];
    if (ch == r'\') {
      j += 2;
      continue;
    }
    if (ch == r'$' && j + 1 < src.length && src[j + 1] == '{') {
      var depth = 1;
      j += 2;
      while (j < src.length && depth > 0) {
        if (src[j] == '{') depth++;
        if (src[j] == '}') depth--;
        j++;
      }
      continue;
    }
    if (ch == r'$') {
      j++;
      while (j < src.length && RegExp(r'\w').hasMatch(src[j])) {
        j++;
      }
      continue;
    }
    out.write(ch);
    j++;
  }
  return out.toString();
}

void main() {
  test('no hard-coded Text literals in lib/', () {
    final textCall = RegExp(r'''Text\(\s*(?=['"])''');
    final offenders = <String>[];
    final stale = <String>{..._pending};
    for (final f in Directory('lib').listSync(recursive: true)) {
      if (f is! File || !f.path.endsWith('.dart')) continue;
      final path = f.path.replaceAll(r'\', '/');
      if (path.contains('/l10n/') || _allowed.contains(path)) continue;
      final src = f.readAsStringSync();
      var hits = 0;
      for (final m in textCall.allMatches(src)) {
        final words =
            _literalText(src, m.end).replaceAll(_universal, '');
        if (RegExp('[A-Za-z]{2,}').hasMatch(words)) {
          hits++;
          if (!_pending.contains(path)) {
            final line = src.substring(0, m.start).split('\n').length;
            offenders.add('$path:$line');
          }
        }
      }
      if (hits > 0) stale.remove(path);
    }
    expect(offenders, isEmpty);
    expect(stale, isEmpty, reason: 'translated now: remove from _pending');
  });

  test('every English key has an Urdu value with the same placeholders', () {
    final en = _arb('en');
    final ur = _arb('ur');
    final placeholders = RegExp(r'\{\w+\}');
    Set<String> ph(String s) =>
        placeholders.allMatches(s).map((m) => m.group(0)!).toSet();
    final missing = en.keys.where((k) => !ur.containsKey(k)).toList();
    final mismatched =
        en.keys.where((k) => ur.containsKey(k) && !setEquals(ph(en[k]!), ph(ur[k]!)));
    expect(missing, isEmpty);
    expect(mismatched.toList(), isEmpty);
  });

  test('the generated strings exist in English, Urdu and Arabic', () {
    final en = AppLocalizationsEn();
    final ur = AppLocalizationsUr();
    final ar = AppLocalizationsAr();
    expect(en.sosTitle, 'Emergency SOS');
    expect(ur.sosTitle, 'ہنگامی SOS');
    expect(en.sosEta(12), 'ETA: ~12 min');
    expect(ur.sosEta(12), 'متوقع آمد: ~12 منٹ');
    expect(en.attendanceCorrectTitle('Imran'), 'Correct · Imran');
    expect(ur.myTrips, 'میرے ٹرپس');
    // Arabic is switched off; untranslated keys fall back to English.
    expect(ar.noVehiclesFound, en.noVehiclesFound);
  });

  test('Urdu is always available; Arabic stays behind its flag', () {
    expect(normalizeLocaleCode('ur'), 'ur');
    expect(normalizeLocaleCode('en'), 'en');
    expect(normalizeLocaleCode('fr'), 'en');
    expect(normalizeLocaleCode('ar'), kArabicEnabled ? 'ar' : 'en');
  });

  test('labels kept in data code are translated where shown', () {
    final ur = AppLocalizationsUr();
    expect(trUi(ur, 'Settings'), 'سیٹنگز');
    expect(trUi(ur, "Today's Trips"), ur.todaySTrips);
    expect(trUi(AppLocalizationsEn(), 'Settings'), 'Settings');
    expect(trUi(ur, 'not a known label'), 'not a known label');
  });

  test('API values stay English in code and show translated', () {
    final ur = AppLocalizationsUr();
    expect(trUi(ur, 'PendingApproval'), 'منظوری کی منتظر');
    expect(trUi(ur, 'Petrol'), 'پیٹرول');
    expect(trUi(AppLocalizationsEn(), 'WaitingParts'), 'Waiting for parts');
  });

  testWidgets('StatusBadge: Urdu text, colour still from the English value',
      (tester) async {
    await tester.pumpWidget(MaterialApp(
      locale: const Locale('ur'),
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      supportedLocales: AppLocalizations.supportedLocales,
      home: const Scaffold(body: StatusBadge('Cancelled')),
    ));
    await tester.pumpAndSettle();
    expect(find.text('منسوخ'), findsOneWidget);
    final box = tester.widget<Container>(find.descendant(
      of: find.byType(StatusBadge),
      matching: find.byType(Container),
    ));
    final deco = box.decoration! as BoxDecoration;
    expect(
      deco.color,
      AppColors.statusColor('Cancelled').withValues(alpha: 0.12),
    );
  });

  testWidgets('Urdu lays out right to left', (tester) async {
    late TextDirection direction;
    late String text;
    await tester.pumpWidget(MaterialApp(
      locale: const Locale('ur'),
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      supportedLocales: AppLocalizations.supportedLocales,
      home: Builder(builder: (context) {
        direction = Directionality.of(context);
        text = context.l10n.settings;
        return Text(text);
      }),
    ));
    await tester.pumpAndSettle();
    expect(direction, TextDirection.rtl);
    expect(text, 'سیٹنگز');
  });
}
