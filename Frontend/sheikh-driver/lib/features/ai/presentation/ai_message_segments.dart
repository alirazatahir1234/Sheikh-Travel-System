/// A run of assistant text; [preformatted] runs (``` fences or markdown
/// tables) are rendered monospace with horizontal scroll.
class AiMessageSegment {
  const AiMessageSegment(this.text, {this.preformatted = false});
  final String text;
  final bool preformatted;
}

List<AiMessageSegment> splitAiMessage(String content) {
  final out = <AiMessageSegment>[];
  final buf = <String>[];
  var bufPre = false;

  void flush() {
    if (buf.isEmpty) return;
    final text = buf.join('\n');
    if (text.trim().isNotEmpty) {
      out.add(AiMessageSegment(
        bufPre ? text : text.trim(),
        preformatted: bufPre,
      ));
    }
    buf.clear();
  }

  var inFence = false;
  for (final line in content.split('\n')) {
    final trimmed = line.trimLeft();
    if (trimmed.startsWith('```')) {
      flush();
      inFence = !inFence;
      bufPre = inFence;
      continue;
    }
    if (inFence) {
      buf.add(line);
      continue;
    }
    final isTableRow = trimmed.startsWith('|') && trimmed.length > 1;
    if (isTableRow != bufPre) {
      flush();
      bufPre = isTableRow;
    }
    buf.add(line);
  }
  flush();

  return out.isEmpty ? [AiMessageSegment(content)] : out;
}

/// A run of inline text; [bold] comes from markdown `**…**`.
class AiInlineSpan {
  const AiInlineSpan(this.text, {this.bold = false});
  final String text;
  final bool bold;
}

final _boldPattern = RegExp(r'\*\*(.+?)\*\*');

/// Splits one line into plain and bold runs so `**x**` never shows as raw
/// asterisks.
List<AiInlineSpan> parseAiInline(String text) {
  final out = <AiInlineSpan>[];
  var last = 0;
  for (final m in _boldPattern.allMatches(text)) {
    if (m.start > last) out.add(AiInlineSpan(text.substring(last, m.start)));
    out.add(AiInlineSpan(m.group(1)!, bold: true));
    last = m.end;
  }
  if (last < text.length) out.add(AiInlineSpan(text.substring(last)));
  return out.isEmpty ? [AiInlineSpan(text)] : out;
}

enum AiTextBlockKind { paragraph, bullet, heading }

class AiTextBlock {
  const AiTextBlock(this.kind, this.text);
  final AiTextBlockKind kind;
  final String text;
}

final _bulletPattern = RegExp(r'^\s*(?:[-*•]|\d+[.)])\s+(.*)$');
final _headingPattern = RegExp(r'^\s*#{1,6}\s+(.*)$');

/// Paragraphs, bullets and headings of a non-preformatted answer segment.
List<AiTextBlock> parseAiBlocks(String text) {
  final out = <AiTextBlock>[];
  final para = <String>[];

  void flush() {
    if (para.isEmpty) return;
    out.add(AiTextBlock(AiTextBlockKind.paragraph, para.join('\n')));
    para.clear();
  }

  for (final line in text.split('\n')) {
    if (line.trim().isEmpty) {
      flush();
      continue;
    }
    final bullet = _bulletPattern.firstMatch(line);
    if (bullet != null) {
      flush();
      out.add(AiTextBlock(AiTextBlockKind.bullet, bullet.group(1)!.trim()));
      continue;
    }
    final heading = _headingPattern.firstMatch(line);
    if (heading != null) {
      flush();
      out.add(AiTextBlock(AiTextBlockKind.heading, heading.group(1)!.trim()));
      continue;
    }
    para.add(line.trim());
  }
  flush();
  return out;
}

/// One `**Label**: 60%` line of an answer, shown as a tile.
class AiMetric {
  const AiMetric({required this.label, required this.value, this.fraction});
  final String label;

  /// As written by the assistant, e.g. `60%` or `100`.
  final String value;

  /// 0..1 when the value is a percentage; null otherwise (no bar is drawn).
  final double? fraction;
}

class AiMetricExtraction {
  const AiMetricExtraction(this.metrics, this.remainder);
  final List<AiMetric> metrics;

  /// The answer text without the metric lines (unchanged when none found).
  final String remainder;
}

final _metricPattern = RegExp(
  r'^\s*[-*•]\s+\*\*(.{2,28}?):?\*\*\s*:?\s*(\d{1,6}(?:\.\d+)?)\s*(%?)\s*$',
);

/// Pulls metric bullets out of an answer. Only when there are at least three,
/// so an ordinary bullet list is never turned into tiles. Values are shown as
/// the assistant wrote them; no good/bad judgement is added here.
AiMetricExtraction extractAiMetrics(String content) {
  final metrics = <AiMetric>[];
  final rest = <String>[];
  var inFence = false;
  for (final line in content.split('\n')) {
    if (line.trimLeft().startsWith('```')) inFence = !inFence;
    final m = inFence ? null : _metricPattern.firstMatch(line);
    if (m == null) {
      rest.add(line);
      continue;
    }
    final number = m.group(2)!;
    final percent = m.group(3)!.isNotEmpty;
    final parsed = double.tryParse(number);
    metrics.add(AiMetric(
      label: m.group(1)!.trim(),
      value: percent ? '$number%' : number,
      fraction: percent && parsed != null
          ? (parsed / 100).clamp(0.0, 1.0).toDouble()
          : null,
    ));
  }
  if (metrics.length < 3) return AiMetricExtraction(const [], content);
  final remainder =
      rest.join('\n').replaceAll(RegExp(r'\n{3,}'), '\n\n').trim();
  return AiMetricExtraction(metrics, remainder);
}
