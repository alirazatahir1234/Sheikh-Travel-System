import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:speech_to_text/speech_to_text.dart';

import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../data/driver_issue_api.dart';
import '../domain/report_issue_models.dart';

/// Speech languages for the report (on-device recognition; Urdu first, as drivers speak it).
enum ReportVoiceLanguage {
  urdu('ur_PK', 'اردو'),
  english('en_US', 'English');

  const ReportVoiceLanguage(this.localeId, this.label);
  final String localeId;
  final String label;
}

/// Design screen 7: the driver says or types what is wrong; the server's fixed safety rules answer with what to do
/// now (Urdu and English) using the vehicle's live tracker data, and the manager gets a maintenance request.
class ReportIssueScreen extends ConsumerStatefulWidget {
  const ReportIssueScreen({super.key, this.speech});

  /// Injected in tests; the real recogniser otherwise.
  final SpeechToText? speech;

  @override
  ConsumerState<ReportIssueScreen> createState() => _ReportIssueScreenState();
}

class _ReportIssueScreenState extends ConsumerState<ReportIssueScreen> {
  late final SpeechToText _speech = widget.speech ?? SpeechToText();
  final _text = TextEditingController();
  ReportVoiceLanguage _language = ReportVoiceLanguage.urdu;
  bool _speechReady = false;
  bool _listening = false;
  bool _stopped = false;
  bool _passengers = false;
  bool _busy = false;
  ReportIssueResult? _result;

  @override
  void initState() {
    super.initState();
    unawaited(_initSpeech());
  }

  Future<void> _initSpeech() async {
    try {
      final ok = await _speech.initialize(
        onStatus: (s) {
          if ((s == 'done' || s == 'notListening') && mounted) setState(() => _listening = false);
        },
        onError: (_) {
          if (mounted) setState(() => _listening = false);
        },
      );
      if (mounted) setState(() => _speechReady = ok);
    } catch (_) {
      if (mounted) setState(() => _speechReady = false);
    }
  }

  @override
  void dispose() {
    _text.dispose();
    unawaited(_speech.stop());
    super.dispose();
  }

  Future<void> _toggleVoice() async {
    if (!_speechReady) {
      _snack('Voice is not available on this phone. Type the message instead.');
      return;
    }
    if (_listening) {
      await _speech.stop();
      setState(() => _listening = false);
      return;
    }
    setState(() => _listening = true);
    await _speech.listen(
      listenOptions: SpeechListenOptions(localeId: _language.localeId, listenMode: ListenMode.dictation),
      onResult: (r) => setState(() => _text.text = r.recognizedWords),
    );
  }

  Future<void> _send({bool roadside = false}) async {
    final text = _text.text.trim();
    if (text.length < 3 && !roadside) {
      _snack('Say or type what is wrong.');
      return;
    }
    setState(() => _busy = true);
    try {
      final r = await ref.read(driverIssueApiProvider).report(
            text: text.isEmpty ? 'Roadside help requested' : text,
            vehicleStopped: _stopped || roadside,
            passengersOnBoard: _passengers,
            roadsideHelp: roadside,
          );
      if (mounted) setState(() => _result = r);
    } catch (e) {
      _snack(ErrorHandler.message(e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  void _snack(String m) {
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(m)));
  }

  @override
  Widget build(BuildContext context) {
    final r = _result;
    return Scaffold(
      appBar: AppBar(title: const Text('Report a problem')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            if (r != null) _AdviceCard(result: r) else ...[
              const Text(
                'Say or type what is wrong. You get advice at once, and your manager gets the report.',
                style: TextStyle(fontSize: 14),
              ),
              const SizedBox(height: 12),
              SegmentedButton<ReportVoiceLanguage>(
                segments: [for (final l in ReportVoiceLanguage.values) ButtonSegment(value: l, label: Text(l.label))],
                selected: {_language},
                onSelectionChanged: (s) => setState(() => _language = s.first),
              ),
              const SizedBox(height: 12),
              TextField(
                key: const ValueKey('issue-text'),
                controller: _text,
                minLines: 3,
                maxLines: 6,
                maxLength: 1500,
                decoration: const InputDecoration(
                  labelText: 'Message',
                  hintText: 'Type or speak in Urdu / English',
                  border: OutlineInputBorder(),
                ),
              ),
              Row(
                children: [
                  IconButton.filledTonal(
                    key: const ValueKey('issue-mic'),
                    tooltip: _listening ? 'Stop recording' : 'Record voice note',
                    onPressed: _busy ? null : _toggleVoice,
                    icon: Icon(_listening ? Icons.stop : Icons.mic),
                  ),
                  const SizedBox(width: 8),
                  Expanded(
                    child: Text(
                      _listening ? 'Listening… speak now' : 'Tap the mic to speak',
                      style: const TextStyle(fontSize: 13),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 8),
              Wrap(
                spacing: 8,
                runSpacing: 4,
                children: [
                  FilterChip(
                    key: const ValueKey('issue-stopped'),
                    label: const Text('Gaari ruk gayi hai · Vehicle stopped'),
                    selected: _stopped,
                    onSelected: (v) => setState(() => _stopped = v),
                  ),
                  FilterChip(
                    key: const ValueKey('issue-passengers'),
                    label: const Text('Passengers hain · Passengers on board'),
                    selected: _passengers,
                    onSelected: (v) => setState(() => _passengers = v),
                  ),
                ],
              ),
              const SizedBox(height: 16),
              FilledButton(
                key: const ValueKey('issue-send'),
                onPressed: _busy ? null : () => _send(),
                style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
                child: Text(_busy ? 'Sending…' : 'Send report'),
              ),
            ],
            const SizedBox(height: 12),
            OutlinedButton.icon(
              key: const ValueKey('issue-roadside'),
              onPressed: _busy ? null : () => _send(roadside: true),
              icon: const Icon(Icons.support_agent),
              label: const Text('Request roadside help'),
              style: OutlinedButton.styleFrom(
                minimumSize: const Size.fromHeight(48),
                foregroundColor: AppColors.error,
              ),
            ),
            if (r != null) ...[
              const SizedBox(height: 8),
              TextButton(
                onPressed: () => setState(() {
                  _result = null;
                  _text.clear();
                }),
                child: const Text('Report something else'),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _AdviceCard extends StatelessWidget {
  const _AdviceCard({required this.result});

  final ReportIssueResult result;

  @override
  Widget build(BuildContext context) {
    final urgent = result.isUrgent;
    final tone = urgent ? AppColors.error : AppColors.warning;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Container(
          key: const ValueKey('issue-advice'),
          padding: const EdgeInsets.all(14),
          decoration: BoxDecoration(
            color: tone.withValues(alpha: 0.08),
            borderRadius: BorderRadius.circular(14),
            border: Border.all(color: tone.withValues(alpha: 0.35)),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(result.adviceTitle, style: TextStyle(fontWeight: FontWeight.w800, fontSize: 16, color: tone)),
              const SizedBox(height: 8),
              Text(result.adviceUrdu, style: const TextStyle(fontSize: 15)),
              const SizedBox(height: 6),
              Text(result.adviceEnglish, style: const TextStyle(fontSize: 13.5)),
            ],
          ),
        ),
        if (result.facts.isNotEmpty) ...[
          const SizedBox(height: 12),
          Text('Live from ${result.plate}', style: const TextStyle(fontWeight: FontWeight.w700)),
          const SizedBox(height: 4),
          for (final f in result.facts)
            Padding(
              padding: const EdgeInsets.only(top: 2),
              child: Row(children: [const Text('•  '), Expanded(child: Text(f))]),
            ),
        ],
        const SizedBox(height: 12),
        Text(
          'Your manager and the workshop have your report (${result.requestNumber}).',
          style: const TextStyle(fontSize: 13),
        ),
      ],
    );
  }
}
