import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/dashboard/presentation/widgets/command_dashboard_widgets.dart';

import '../helpers/small_phone.dart';

/// The search behind "Find a vehicle, driver or trip", with the keyboard open.
void main() {
  setUpAll(loadAppFont);

  for (final phone in phoneCases) {
    testWidgets('filters and hint fit above the keyboard: $phone',
        (tester) async {
      await pumpPhone(
        tester,
        Builder(
          builder: (context) => TextButton(
            onPressed: () => showUniversalSearchSheet(
              context,
              initialShowFilters: true,
            ),
            child: const Text('open'),
          ),
        ),
        phone: phone,
        shellBar: false,
      );
      await tester.tap(find.text('open'));
      tester.view.viewInsets = const FakeViewPadding(bottom: 250);
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      // The list has room; it had none before.
      final list = find.ancestor(
        of: find.byType(ActionChip).first,
        matching: find.byType(ListView),
      );
      expect(tester.getSize(list).height, greaterThan(90));
      if (phone.locale.languageCode == 'ur') {
        expect(find.text('Vehicles'), findsNothing);
      }
    });
  }
}
