import 'dart:async';
import 'dart:math';

import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import '../../../core/l10n/l10n.dart';
import '../domain/ai_assistant_catalog.dart';
import '../domain/ai_assistant_theme.dart';
import 'widgets/ai_assistant_app_bar.dart';

class AiAssistantHomeScreen extends StatefulWidget {
  const AiAssistantHomeScreen({super.key});

  @override
  State<AiAssistantHomeScreen> createState() => _AiAssistantHomeScreenState();
}

class _AiAssistantHomeScreenState extends State<AiAssistantHomeScreen> {
  late List<String> _tryAsking;

  @override
  void initState() {
    super.initState();
    _tryAsking = _pickTryAsking();
  }

  List<String> _pickTryAsking() {
    final pool = List<String>.from(AiAssistantCatalog.tryAskingPool);
    pool.shuffle(Random());
    return pool.take(3).toList();
  }

  void _openChat(String prompt) {
    unawaited(context.push(
      '/ai/chat?q=${Uri.encodeComponent(prompt.trim())}',
    ));
  }

  @override
  Widget build(BuildContext context) {
    final ui = AiUi.of(context);
    return Scaffold(
      backgroundColor: ui.surface,
      appBar: const AiAssistantAppBar(),
      body: Column(
        children: [
          Expanded(
            child: ListView(
              padding: const EdgeInsets.fromLTRB(16, 20, 16, 16),
              children: [
                Text(
                  context.l10n.howCanIHelpYouToday,
                  style: TextStyle(
                    fontSize: 24,
                    height: 1.2,
                    fontWeight: FontWeight.w800,
                    letterSpacing: -0.4,
                    color: ui.ink,
                  ),
                ),
                const SizedBox(height: 8),
                Text(
                  context.l10n.askAnythingAboutYourFleetVehicles,
                  style: TextStyle(fontSize: 14, height: 1.5, color: ui.muted),
                ),
                const SizedBox(height: 16),
                GridView.count(
                  crossAxisCount: 2,
                  shrinkWrap: true,
                  physics: const NeverScrollableScrollPhysics(),
                  mainAxisSpacing: 10,
                  crossAxisSpacing: 10,
                  childAspectRatio: 1.22,
                  children: [
                    for (final f in AiAssistantCatalog.features)
                      _FeatureCard(
                        feature: f,
                        onTap: () => _openChat(f.prompt),
                      ),
                  ],
                ),
                const SizedBox(height: 20),
                Row(
                  children: [
                    Expanded(
                      child: Text(
                        context.l10n.tryAsking.toUpperCase(),
                        style: TextStyle(
                          fontSize: 11,
                          fontWeight: FontWeight.w700,
                          letterSpacing: 0.7,
                          color: ui.muted,
                        ),
                      ),
                    ),
                    IconButton(
                      tooltip: context.l10n.shuffleSuggestions,
                      visualDensity: VisualDensity.compact,
                      onPressed: () =>
                          setState(() => _tryAsking = _pickTryAsking()),
                      icon: Icon(Icons.refresh_rounded, color: ui.muted),
                    ),
                  ],
                ),
                for (final q in _tryAsking)
                  _TryAskingRow(text: q, onTap: () => _openChat(q)),
              ],
            ),
          ),
          _AskBar(onTap: () => unawaited(context.push('/ai/chat'))),
        ],
      ),
    );
  }
}

class _FeatureCard extends StatelessWidget {
  const _FeatureCard({required this.feature, required this.onTap});

  final AiAssistantFeature feature;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final ui = AiUi.of(context);
    return Material(
      color: ui.card,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: BorderSide(color: ui.line),
      ),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Container(
                width: 36,
                height: 36,
                decoration: BoxDecoration(
                  color: ui.violetSoft,
                  borderRadius: BorderRadius.circular(10),
                ),
                child: Icon(feature.icon, size: 19, color: ui.violetText),
              ),
              const Spacer(),
              Text(
                feature.title,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  fontSize: 14.5,
                  fontWeight: FontWeight.w700,
                  color: ui.ink,
                ),
              ),
              const SizedBox(height: 3),
              Text(
                feature.subtitle,
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(fontSize: 12.5, height: 1.35, color: ui.muted),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _TryAskingRow extends StatelessWidget {
  const _TryAskingRow({required this.text, required this.onTap});

  final String text;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final ui = AiUi.of(context);
    return InkWell(
      onTap: onTap,
      child: Container(
        constraints: const BoxConstraints(minHeight: 48),
        padding: const EdgeInsets.symmetric(horizontal: 4, vertical: 10),
        decoration: BoxDecoration(
          border: Border(bottom: BorderSide(color: ui.lineSoft)),
        ),
        child: Row(
          children: [
            Expanded(
              child: Text(
                text,
                style: TextStyle(
                  fontSize: 14,
                  fontWeight: FontWeight.w500,
                  color: ui.ink,
                ),
              ),
            ),
            const SizedBox(width: 10),
            Icon(Icons.north_east_rounded, size: 16, color: ui.muted),
          ],
        ),
      ),
    );
  }
}

/// Tap target that looks like the chat composer and opens an empty chat.
class _AskBar extends StatelessWidget {
  const _AskBar({required this.onTap});

  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final ui = AiUi.of(context);
    return Container(
      decoration: BoxDecoration(
        color: ui.surface,
        border: Border(top: BorderSide(color: ui.lineSoft)),
      ),
      padding: const EdgeInsets.fromLTRB(16, 10, 16, 12),
      child: Material(
        color: ui.card,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(18),
          side: BorderSide(color: ui.controlLine, width: 1.5),
        ),
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsetsDirectional.fromSTEB(16, 8, 8, 8),
            child: Row(
              children: [
                Expanded(
                  child: Text(
                    context.l10n.askAnythingAboutYourFleetVehicles,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(
                      fontSize: 15,
                      fontWeight: FontWeight.w500,
                      color: ui.muted,
                    ),
                  ),
                ),
                const SizedBox(width: 8),
                Container(
                  width: 48,
                  height: 44,
                  decoration: BoxDecoration(
                    color: AiUi.teal,
                    borderRadius: BorderRadius.circular(12),
                  ),
                  child: const Icon(
                    Icons.arrow_forward_rounded,
                    size: 20,
                    color: Colors.white,
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
