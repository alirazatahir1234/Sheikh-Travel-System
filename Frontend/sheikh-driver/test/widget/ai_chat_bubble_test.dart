import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/ai/domain/ai_chat_models.dart';
import 'package:sheikh_go_driver/features/ai/presentation/widgets/ai_chat_bubble.dart';

void main() {
  testWidgets('assistant answer shows metric tiles and no raw markdown',
      (tester) async {
    await tester.pumpWidget(
      MaterialApp(
        home: Scaffold(
          body: SingleChildScrollView(
            child: AiChatBubbleTile(
              maxWidth: 320,
              bubble: AiChatBubble(
                role: 'assistant',
                content: 'This week:\n\n'
                    '- **Fleet Health**: 60%\n'
                    '- **GPS Online**: 100%\n'
                    '- **Driver Score**: 100\n\n'
                    'Drivers are **performing well**.',
                createdAt: DateTime.utc(2026, 12, 6, 9, 25),
              ),
            ),
          ),
        ),
      ),
    );

    expect(find.text('Fleet Health'), findsOneWidget);
    expect(find.text('60%'), findsOneWidget);
    expect(find.text('100'), findsOneWidget);
    expect(find.textContaining('**', findRichText: true), findsNothing);
    expect(find.byType(LinearProgressIndicator), findsNWidgets(2));
  });
}
