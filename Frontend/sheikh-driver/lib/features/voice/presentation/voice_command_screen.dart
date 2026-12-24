import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';
import 'package:permission_handler/permission_handler.dart';
import 'package:speech_to_text/speech_to_text.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/offline/offline_models.dart';
import '../../../core/offline/offline_outbox.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../data/voice_command_api.dart';
import '../domain/voice_speech_locale.dart';
import 'voice_speech_prefs.dart';
import '../../../core/l10n/l10n.dart';
import '../../sos/domain/sos_position.dart';

class VoiceCommandScreen extends ConsumerStatefulWidget {
  const VoiceCommandScreen({super.key});

  @override
  ConsumerState<VoiceCommandScreen> createState() => _VoiceCommandScreenState();
}

class _VoiceCommandScreenState extends ConsumerState<VoiceCommandScreen> {
  final _speech = SpeechToText();
  final _manual = TextEditingController();
  VoiceSpeechLocale _locale = VoiceSpeechLocale.en;
  String? _intent; // null = auto
  bool _listening = false;
  bool _initializing = true;
  bool _available = false;
  String _partial = '';
  bool _submitting = false;

  @override
  void initState() {
    super.initState();
    unawaited(_bootstrap());
  }

  Future<void> _bootstrap() async {
    final saved = await VoiceSpeechPrefs.loadLocale();
    // Initialise up front only when the microphone is already allowed, so
    // opening the screen never shows a permission prompt out of context.
    if (await Permission.microphone.isGranted) {
      _available = await _initSpeech();
    }
    if (mounted) {
      setState(() {
        _locale = saved;
        _initializing = false;
      });
    }
  }

  Future<bool> _initSpeech() => _speech.initialize(
        onStatus: (s) {
          if (s == 'done' || s == 'notListening') {
            if (mounted) setState(() => _listening = false);
          }
        },
        onError: (_) {
          if (mounted) setState(() => _listening = false);
        },
      );

  /// Asks for the microphone first, so a denial is reported as a permission
  /// problem (with a Settings shortcut) rather than "not available".
  Future<bool> _ensureSpeech() async {
    if (_available) return true;
    final mic = await Permission.microphone.request();
    if (!mounted) return false;
    if (!mic.isGranted) {
      _snack(
        context.l10n.microphonePermissionIsNeededForVoice,
        action: mic.isPermanentlyDenied
            ? SnackBarAction(
                label: context.l10n.settings, onPressed: openAppSettings)
            : null,
      );
      return false;
    }
    _available = await _initSpeech();
    if (!mounted) return false;
    if (!_available) {
      _snack(context.l10n.speechRecognitionIsNotAvailableOn);
    }
    return _available;
  }

  @override
  void dispose() {
    _manual.dispose();
    // cancel(), not stop(): stop() can still deliver a final result to a
    // disposed screen.
    unawaited(_speech.cancel());
    super.dispose();
  }

  Future<void> _toggleListen() async {
    if (!await _ensureSpeech()) return;
    if (!mounted) return;
    if (_listening) {
      await _speech.stop();
      if (mounted) setState(() => _listening = false);
      return;
    }

    setState(() {
      _listening = true;
      _partial = '';
    });

    await _speech.listen(
      listenOptions: SpeechListenOptions(
        localeId: _locale.speechTag,
        listenMode: ListenMode.confirmation,
      ),
      onResult: (result) {
        if (!mounted) return;
        setState(() {
          _partial = result.recognizedWords;
          if (result.finalResult) {
            _manual.text = result.recognizedWords;
            _listening = false;
          }
        });
      },
    );
  }

  Future<void> _submit() async {
    final text = _manual.text.trim();
    if (text.isEmpty) {
      _snack(context.l10n.sayOrTypeMessageFirst);
      return;
    }
    setState(() => _submitting = true);
    try {
      // A fresh fix (or a recent cached one): an hours-old position would
      // send an SOS to the wrong place.
      final pos = await currentSosPosition();

      final clientOpId = OfflineOutbox.newId();
      final api = ref.read(voiceCommandApiProvider);
      final result = await api.submit(
        transcript: text,
        language: _locale,
        intent: _intent,
        clientOpId: clientOpId,
        latitude: pos?.latitude,
        longitude: pos?.longitude,
      );

      if (!mounted) return;
      if (result.queuedOffline) {
        _snack(context.l10n.savedOfflineWillSyncWhenConnected);
      } else {
        _snack(
          result.resolvedIntent.toLowerCase() == 'sos'
              ? context.l10n.sosSentToDispatch
              : context.l10n.sent(result.resolvedIntent),
        );
        _manual.clear();
        setState(() => _partial = '');
      }
    } on OfflineQueuedException catch (e) {
      _snack(e.message);
    } catch (e) {
      _snack('$e');
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  void _snack(String msg, {SnackBarAction? action}) {
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(msg),
        action: action,
        duration: const Duration(seconds: 3),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Text(context.l10n.voiceCommands),
      ),
      body: _initializing
          ? Center(
              child: SgBrandLoader(message: context.l10n.preparingMicrophone))
          : ListView(
              padding: const EdgeInsets.fromLTRB(20, 12, 20, 32),
              children: [
                Text(
                  context.l10n.speakInArabicEnglishOrGerman,
                  style: Theme.of(context).textTheme.bodyMedium?.copyWith(
                        color: context.sg.textSecondary,
                      ),
                ),
                const SizedBox(height: 20),
                Text(context.l10n.recognitionLanguage,
                    style: Theme.of(context).textTheme.titleSmall),
                const SizedBox(height: 8),
                SegmentedButton<VoiceSpeechLocale>(
                  segments: VoiceSpeechLocale.values
                      .map(
                        (l) => ButtonSegment(
                          value: l,
                          label: Text(l.label,
                              style: const TextStyle(fontSize: 12)),
                        ),
                      )
                      .toList(),
                  selected: {_locale},
                  onSelectionChanged: (s) async {
                    final next = s.first;
                    setState(() => _locale = next);
                    await VoiceSpeechPrefs.saveLocale(next);
                  },
                ),
                const SizedBox(height: 16),
                Text(context.l10n.sendAs,
                    style: Theme.of(context).textTheme.titleSmall),
                const SizedBox(height: 8),
                Wrap(
                  spacing: 8,
                  children: [
                    ChoiceChip(
                      label: Text(context.l10n.auto),
                      selected: _intent == null,
                      onSelected: (_) => setState(() => _intent = null),
                    ),
                    ChoiceChip(
                      label: Text(context.l10n.message),
                      selected: _intent == 'message',
                      onSelected: (_) => setState(() => _intent = 'message'),
                    ),
                    ChoiceChip(
                      label: Text(context.l10n.alert),
                      selected: _intent == 'alert',
                      onSelected: (_) => setState(() => _intent = 'alert'),
                    ),
                    ChoiceChip(
                      label: const Text('SOS'),
                      selected: _intent == 'sos',
                      onSelected: (_) => setState(() => _intent = 'sos'),
                    ),
                  ],
                ),
                const SizedBox(height: 24),
                Center(
                  child: Column(
                    children: [
                      Material(
                        color: _listening
                            ? context.sg.danger.withValues(alpha: 0.15)
                            : context.sg.brand.withValues(alpha: 0.12),
                        shape: const CircleBorder(),
                        child: InkWell(
                          customBorder: const CircleBorder(),
                          onTap: _submitting ? null : _toggleListen,
                          child: SizedBox(
                            width: 96,
                            height: 96,
                            child: Icon(
                              _listening ? Icons.mic : Icons.mic_none_rounded,
                              size: 44,
                              color: _listening
                                  ? context.sg.danger
                                  : context.sg.brand,
                            ),
                          ),
                        ),
                      ),
                      const SizedBox(height: 8),
                      Text(
                        _listening
                            ? context.l10n.listening
                            : context.l10n.tapToSpeak,
                        style: TextStyle(
                          color: context.sg.textSecondary,
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                      if (_partial.isNotEmpty)
                        Padding(
                          padding: const EdgeInsets.only(top: 8),
                          child: Text(
                            _partial,
                            textAlign: TextAlign.center,
                            style: const TextStyle(fontStyle: FontStyle.italic),
                          ),
                        ),
                    ],
                  ),
                ),
                const SizedBox(height: 20),
                TextField(
                  controller: _manual,
                  maxLines: 4,
                  decoration: InputDecoration(
                    labelText: context.l10n.transcript,
                    hintText: context.l10n.editBeforeSending,
                    border: const OutlineInputBorder(),
                  ),
                ),
                const SizedBox(height: 16),
                FilledButton.icon(
                  onPressed: _submitting ? null : _submit,
                  icon: _submitting
                      ? const SizedBox(
                          width: 18,
                          height: 18,
                          child: CircularProgressIndicator(strokeWidth: 2),
                        )
                      : const Icon(Icons.send_rounded),
                  label: Text(_submitting
                      ? context.l10n.sending
                      : context.l10n.sendToDispatch),
                ),
              ],
            ),
    );
  }
}
