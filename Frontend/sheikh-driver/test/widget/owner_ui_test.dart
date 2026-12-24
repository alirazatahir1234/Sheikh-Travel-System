import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/shared/widgets/owner_ui.dart';

import '../helpers/small_phone.dart';

void main() {
  setUpAll(loadAppFont);

  Widget sample(BuildContext _) => OwnerPage(
        bottom: OwnerButtonBar(
          buttons: [
            OwnerButton(label: 'Follow live', big: true, onPressed: () {}),
            OwnerButton(
              label: 'Past trips',
              big: true,
              kind: OwnerButtonKind.outline,
              onPressed: () {},
            ),
          ],
        ),
        children: [
          OwnerTitleRow(
            title: 'Vehicles',
            onBack: () {},
            actions: [
              OwnerButton(
                label: 'Map',
                icon: Icons.map_outlined,
                kind: OwnerButtonKind.white,
                onPressed: () {},
              ),
            ],
          ),
          OwnerSearchField(hint: 'Plate or driver', onChanged: (_) {}),
          OwnerChoices<int>(
            selected: 0,
            onPick: (_) {},
            choices: const [
              OwnerChoice(0, 'All', count: 128),
              OwnerChoice(1, 'Moving', count: 97),
              OwnerChoice(2, 'Parked', count: 24),
              OwnerChoice(3, 'No signal', count: 7),
            ],
          ),
          OwnerNotice(
            text: 'Could not check: service, papers',
            action: 'Try again',
            onAction: () {},
          ),
          OwnerSection(
            title: 'Money and papers',
            children: [
              OwnerRow(
                title: 'Papers',
                value: 'Permit ends in 15\u00a0days',
                valueTone: OwnerTone.warn,
                onTap: () {},
              ),
              OwnerRow(
                icon: Icons.build_outlined,
                title: 'Service and repair',
                onTap: () {},
                last: true,
              ),
            ],
          ),
        ],
      );

  for (final phone in phoneCases) {
    testWidgets('shared parts fit $phone', (tester) async {
      await pumpPhone(tester, Builder(builder: sample), phone: phone);
      await expectFits(tester);
    });
  }

  testWidgets('the fit check sees cut text, split words and small buttons',
      (tester) async {
    await pumpPhone(
      tester,
      Scaffold(
        body: Column(
          children: [
            const SizedBox(
              width: 60,
              child: Text(
                'Notifications',
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
              ),
            ),
            const SizedBox(width: 60, child: Text('Notifications')),
            InkWell(
              onTap: () {},
              child: const SizedBox(width: 30, height: 30, child: Text('x')),
            ),
          ],
        ),
      ),
    );
    final problems = layoutProblems(tester).join('\n');
    expect(problems, contains('cut with dots'));
    expect(problems, contains('word split'));
    expect(problems, contains('small button'));
  });

  testWidgets('confirm sheet scrolls on the smallest phone', (tester) async {
    final phone = phoneCases[1];
    late BuildContext page;
    await pumpPhone(
      tester,
      Builder(
        builder: (context) {
          page = context;
          return const SizedBox();
        },
      ),
      phone: phone,
    );
    final answer = showOwnerConfirm(
      page,
      title: 'Is this SOS over?',
      body: 'It will move to Done for everyone in your company. ' * 6,
      yes: 'Yes, done',
      no: 'Not yet',
    );
    await tester.pumpAndSettle();
    await expectFits(tester);
    await tester.ensureVisible(find.text('Yes, done'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Yes, done'));
    await tester.pumpAndSettle();
    expect(await answer, isTrue);
  });
}
