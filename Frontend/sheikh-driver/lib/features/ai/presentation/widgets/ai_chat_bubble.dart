import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:intl/intl.dart';
import '../../../fleet/domain/gps_freshness.dart';
import '../../domain/ai_assistant_theme.dart';
import '../../domain/ai_chat_models.dart';
import '../../domain/ai_structured_payload.dart';
import '../ai_message_segments.dart';
import 'ai_structured_cards.dart';
import 'sg_ai_robot.dart';

class AiChatBubbleTile extends StatelessWidget {
  const AiChatBubbleTile({
    super.key,
    required this.bubble,
    required this.maxWidth,
  });

  final AiChatBubble bubble;

  /// Width cap for the user's bubble. Assistant answers use the full column.
  final double maxWidth;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 18),
      child: bubble.isUser
          ? _UserMessage(bubble: bubble, maxWidth: maxWidth)
          : _AssistantAnswer(bubble: bubble),
    );
  }
}

class _UserMessage extends StatelessWidget {
  const _UserMessage({required this.bubble, required this.maxWidth});

  final AiChatBubble bubble;
  final double maxWidth;

  @override
  Widget build(BuildContext context) {
    final ui = AiUi.of(context);
    final time = DateFormat('h:mm a')
        .format((bubble.createdAt ?? DateTime.now()).toLocal());
    return Column(
      crossAxisAlignment: CrossAxisAlignment.end,
      children: [
        ConstrainedBox(
          constraints: BoxConstraints(maxWidth: maxWidth),
          child: DecoratedBox(
            decoration: BoxDecoration(
              color: ui.userBubble,
              borderRadius: const BorderRadiusDirectional.only(
                topStart: Radius.circular(16),
                topEnd: Radius.circular(16),
                bottomStart: Radius.circular(16),
                bottomEnd: Radius.circular(4),
              ),
            ),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
              child: SelectableText(
                bubble.content,
                style: TextStyle(
                  fontSize: 14.5,
                  height: 1.45,
                  fontWeight: FontWeight.w500,
                  color: ui.ink,
                ),
              ),
            ),
          ),
        ),
        const SizedBox(height: 4),
        Text(time, style: TextStyle(fontSize: 11, color: ui.muted)),
      ],
    );
  }
}

class _AssistantAnswer extends StatelessWidget {
  const _AssistantAnswer({required this.bubble});

  final AiChatBubble bubble;

  @override
  Widget build(BuildContext context) {
    final ui = AiUi.of(context);
    final structured = parseAiStructuredPayload(
      bubble.structuredPayload,
      toolUsed: bubble.toolUsed,
    );
    final showProse =
        structured?.fleetStatus == null || bubble.content.trim().length > 120;
    final extraction = extractAiMetrics(bubble.content);
    final prose = extraction.remainder.trim();
    final usedLiveData = bubble.tools.isNotEmpty ||
        bubble.toolUsed != null ||
        bubble.cards.isNotEmpty;
    final time = DateFormat('h:mm a')
        .format((bubble.createdAt ?? DateTime.now()).toLocal());

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Row(
          children: [
            const SgAiRobot(size: 24),
            const SizedBox(width: 8),
            if (usedLiveData)
              Flexible(child: _TracePill(ui: ui))
            else
              Text(
                'SheikhGo AI',
                style: TextStyle(
                  fontSize: 12.5,
                  fontWeight: FontWeight.w700,
                  color: ui.muted,
                ),
              ),
          ],
        ),
        if (showProse && prose.isNotEmpty) ...[
          const SizedBox(height: 10),
          _AiProse(text: prose),
        ],
        if (showProse && extraction.metrics.isNotEmpty) ...[
          const SizedBox(height: 12),
          AiMetricGrid(metrics: extraction.metrics),
        ],
        if (structured != null && structured.hasWidgets) ...[
          if (structured.fleetStatus != null) ...[
            const SizedBox(height: 10),
            AiFleetSummaryCard(summary: structured.fleetStatus!),
          ],
          for (final alert in structured.alerts) ...[
            const SizedBox(height: 8),
            AiAlertInsightCard(alert: alert),
          ],
        ],
        for (final card in bubble.cards) ...[
          const SizedBox(height: 8),
          AiVehicleCardTile(card: card),
        ],
        Row(
          children: [
            Expanded(
              child: Text(
                usedLiveData ? 'Live data · as of $time' : time,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(fontSize: 12, color: ui.muted),
              ),
            ),
            IconButton(
              tooltip: 'Copy answer',
              visualDensity: VisualDensity.compact,
              constraints: const BoxConstraints(minWidth: 44, minHeight: 44),
              icon: Icon(Icons.content_copy_rounded, size: 17, color: ui.muted),
              onPressed: () async {
                await Clipboard.setData(ClipboardData(text: bubble.content));
                if (!context.mounted) return;
                ScaffoldMessenger.of(context)
                  ..hideCurrentSnackBar()
                  ..showSnackBar(
                    const SnackBar(
                      content: Text('Copied'),
                      duration: Duration(seconds: 2),
                    ),
                  );
              },
            ),
          ],
        ),
      ],
    );
  }
}

class _TracePill extends StatelessWidget {
  const _TracePill({required this.ui});

  final AiUi ui;

  @override
  Widget build(BuildContext context) {
    return Align(
      alignment: AlignmentDirectional.centerStart,
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
        decoration: BoxDecoration(
          color: ui.pill,
          borderRadius: BorderRadius.circular(999),
          border: Border.all(color: ui.line),
        ),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(Icons.check_rounded, size: 15, color: ui.accent),
            const SizedBox(width: 6),
            Flexible(
              child: Text(
                'Checked live data',
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  fontSize: 12,
                  fontWeight: FontWeight.w600,
                  color: ui.muted,
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// Assistant prose: paragraphs, bullets and headings with markdown bold, and
/// preformatted blocks (tables, code fences) in a scrolling monospace box.
class _AiProse extends StatelessWidget {
  const _AiProse({required this.text});

  final String text;

  @override
  Widget build(BuildContext context) {
    final ui = AiUi.of(context);
    final base = TextStyle(fontSize: 14.5, height: 1.55, color: ui.ink);
    final children = <Widget>[];

    void add(Widget w) {
      if (children.isNotEmpty) children.add(const SizedBox(height: 8));
      children.add(w);
    }

    TextSpan spans(String line, TextStyle style) => TextSpan(
          style: style,
          children: [
            for (final s in parseAiInline(line))
              TextSpan(
                text: s.text,
                style: s.bold
                    ? const TextStyle(fontWeight: FontWeight.w700)
                    : null,
              ),
          ],
        );

    for (final seg in splitAiMessage(text)) {
      if (seg.preformatted) {
        add(_PreformattedBlock(text: seg.text, color: ui.ink));
        continue;
      }
      for (final block in parseAiBlocks(seg.text)) {
        switch (block.kind) {
          case AiTextBlockKind.heading:
            add(SelectableText.rich(
              spans(block.text, base.copyWith(fontWeight: FontWeight.w700)),
            ));
          case AiTextBlockKind.bullet:
            add(Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Padding(
                  padding: const EdgeInsetsDirectional.only(top: 9, end: 10),
                  child: Container(
                    width: 5,
                    height: 5,
                    decoration: BoxDecoration(
                      color: ui.muted,
                      shape: BoxShape.circle,
                    ),
                  ),
                ),
                Expanded(child: SelectableText.rich(spans(block.text, base))),
              ],
            ));
          case AiTextBlockKind.paragraph:
            add(SelectableText.rich(spans(block.text, base)));
        }
      }
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: children,
    );
  }
}

/// Tiles for the metric lines of an answer (label, value, bar for percentages).
class AiMetricGrid extends StatelessWidget {
  const AiMetricGrid({super.key, required this.metrics});

  final List<AiMetric> metrics;

  @override
  Widget build(BuildContext context) {
    final ui = AiUi.of(context);
    return LayoutBuilder(
      builder: (context, constraints) {
        const gap = 8.0;
        final columns = constraints.maxWidth >= 330 ? 3 : 2;
        final width = (constraints.maxWidth - gap * (columns - 1)) / columns;
        return Wrap(
          spacing: gap,
          runSpacing: gap,
          children: [
            for (final m in metrics)
              SizedBox(
                width: width.floorToDouble(),
                child: Semantics(
                  label: '${m.label}: ${m.value}',
                  child: ExcludeSemantics(
                    child: Container(
                      padding: const EdgeInsets.fromLTRB(10, 10, 10, 10),
                      decoration: BoxDecoration(
                        color: ui.card,
                        borderRadius: BorderRadius.circular(14),
                        border: Border.all(color: ui.line),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            m.label,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              fontSize: 11.5,
                              fontWeight: FontWeight.w600,
                              color: ui.muted,
                            ),
                          ),
                          const SizedBox(height: 4),
                          Text(
                            m.value,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              fontSize: 22,
                              height: 1.2,
                              fontWeight: FontWeight.w800,
                              letterSpacing: -0.4,
                              color: ui.ink,
                            ),
                          ),
                          if (m.fraction != null) ...[
                            const SizedBox(height: 8),
                            ClipRRect(
                              borderRadius: BorderRadius.circular(4),
                              child: LinearProgressIndicator(
                                value: m.fraction,
                                minHeight: 4,
                                backgroundColor: ui.track,
                                valueColor:
                                    AlwaysStoppedAnimation<Color>(ui.accent),
                              ),
                            ),
                          ],
                        ],
                      ),
                    ),
                  ),
                ),
              ),
          ],
        );
      },
    );
  }
}

class _PreformattedBlock extends StatelessWidget {
  const _PreformattedBlock({required this.text, required this.color});
  final String text;
  final Color color;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      margin: const EdgeInsets.symmetric(vertical: 4),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.06),
        borderRadius: BorderRadius.circular(6),
      ),
      child: SingleChildScrollView(
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsets.all(8),
        child: SelectableText(
          text,
          style: TextStyle(
            fontFamily: 'monospace',
            fontSize: 12.5,
            height: 1.35,
            color: color,
          ),
        ),
      ),
    );
  }
}

/// Simple vehicle card under an answer: plate, status, address and last update with its
/// Live / Stale / Offline state. No map and no buttons in the app.
class AiVehicleCardTile extends StatelessWidget {
  const AiVehicleCardTile({super.key, required this.card});

  final AiVehicleCard card;

  static Color statusColor(String status) {
    switch (status) {
      case 'Moving':
        return const Color(0xFF15803D);
      case 'Idle':
        return const Color(0xFFB45309);
      case 'Parked':
        return const Color(0xFF1D4ED8);
      case 'SOS':
        return const Color(0xFFB91C1C);
      default:
        return const Color(0xFF475569);
    }
  }

  @override
  Widget build(BuildContext context) {
    final color = statusColor(card.status);
    final theme = Theme.of(context);
    final updated = card.lastUpdateUtc;
    return Semantics(
      label: '${card.title}, ${card.status}',
      child: Container(
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(
          color: theme.colorScheme.surface,
          borderRadius: BorderRadius.circular(14),
          border: Border.all(color: const Color(0xFFD7E5E2)),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                const Icon(Icons.local_shipping_outlined,
                    size: 18, color: Color(0xFF0B7A70)),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    card.title,
                    style: theme.textTheme.titleSmall
                        ?.copyWith(fontWeight: FontWeight.w700),
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
                Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 10, vertical: 3),
                  decoration: BoxDecoration(
                    color: color.withValues(alpha: 0.12),
                    borderRadius: BorderRadius.circular(999),
                  ),
                  child: Text(
                    card.status,
                    style: theme.textTheme.labelSmall
                        ?.copyWith(color: color, fontWeight: FontWeight.w700),
                  ),
                ),
              ],
            ),
            if (card.address != null) ...[
              const SizedBox(height: 8),
              Text(card.address!, style: theme.textTheme.bodySmall),
            ],
            if (updated != null) ...[
              const SizedBox(height: 4),
              Text(
                'Last update ${formatRelativeAge(updated.toLocal())} · ${card.freshness()}',
                style: theme.textTheme.labelSmall
                    ?.copyWith(color: theme.hintColor),
              ),
            ],
          ],
        ),
      ),
    );
  }
}
