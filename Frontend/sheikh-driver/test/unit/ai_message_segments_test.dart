import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/ai/presentation/ai_message_segments.dart';

const _weeklyInsights = '''
The fleet performance for this week is as follows:

- **Fleet Health**: 60%
- **GPS Online**: 100%
- **Maintenance**: 0%
- **Compliance**: 25%
- **Driver Score**: 100
- **Critical Alerts**: 0

This indicates that the GPS coverage is fully online.''';

void main() {
  test('plain text is one non-preformatted segment', () {
    final s = splitAiMessage('Hello fleet');
    expect(s, hasLength(1));
    expect(s.single.preformatted, isFalse);
    expect(s.single.text, 'Hello fleet');
  });

  test('markdown table and code fence become preformatted blocks', () {
    const msg = 'Vehicles:\n| Plate | Status |\n|---|---|\n| ABC | Online |\n'
        'Done.\n```\nselect 1\n```';
    final s = splitAiMessage(msg);
    expect(s.map((e) => e.preformatted), [false, true, false, true]);
    expect(s[1].text, contains('| ABC | Online |'));
    expect(s[3].text, 'select 1');
  });

  test('unterminated fence keeps content', () {
    final s = splitAiMessage('```\ncode');
    expect(s.single.preformatted, isTrue);
    expect(s.single.text, 'code');
  });

  test('empty content falls back to raw', () {
    expect(splitAiMessage('').single.text, '');
  });

  group('parseAiInline', () {
    test('turns **bold** into a bold run without asterisks', () {
      final spans = parseAiInline('GPS is **fully online** today');
      expect(spans.map((s) => s.text).join(), 'GPS is fully online today');
      expect(spans.where((s) => s.bold).single.text, 'fully online');
    });

    test('leaves plain text as one run', () {
      final spans = parseAiInline('No formatting here');
      expect(spans, hasLength(1));
      expect(spans.single.bold, isFalse);
    });
  });

  group('parseAiBlocks', () {
    test('splits paragraphs, bullets and headings', () {
      final blocks = parseAiBlocks('# Title\nIntro line\n\n- one\n2. two');
      expect(blocks.map((b) => b.kind), [
        AiTextBlockKind.heading,
        AiTextBlockKind.paragraph,
        AiTextBlockKind.bullet,
        AiTextBlockKind.bullet,
      ]);
      expect(blocks.last.text, 'two');
    });
  });

  group('extractAiMetrics', () {
    test('pulls the weekly insight lines out as metrics', () {
      final result = extractAiMetrics(_weeklyInsights);
      expect(result.metrics.map((m) => m.label), [
        'Fleet Health',
        'GPS Online',
        'Maintenance',
        'Compliance',
        'Driver Score',
        'Critical Alerts',
      ]);
      expect(result.metrics.first.value, '60%');
      expect(result.metrics.first.fraction, closeTo(0.6, 0.0001));
      // Not a percentage: shown as written, no bar.
      expect(result.metrics[4].value, '100');
      expect(result.metrics[4].fraction, isNull);
      expect(result.remainder, isNot(contains('**')));
      expect(result.remainder, contains('as follows'));
      expect(result.remainder, contains('fully online'));
    });

    test('accepts the colon inside the bold label', () {
      final result = extractAiMetrics(
        '- **Health:** 60%\n- **Online:** 100%\n- **Compliance:** 25%',
      );
      expect(result.metrics, hasLength(3));
      expect(result.metrics.first.label, 'Health');
    });

    test('keeps an ordinary bullet list as text', () {
      const text = '- **Fleet Health**: 60%\n- Check the two idle vehicles';
      final result = extractAiMetrics(text);
      expect(result.metrics, isEmpty);
      expect(result.remainder, text);
    });

    test('does not read numbers inside a code fence', () {
      const text = '```\n- **A1**: 1\n- **B2**: 2\n- **C3**: 3\n```';
      expect(extractAiMetrics(text).metrics, isEmpty);
    });
  });
}
