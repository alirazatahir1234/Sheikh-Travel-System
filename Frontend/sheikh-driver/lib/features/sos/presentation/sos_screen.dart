import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';
import 'package:url_launcher/url_launcher.dart';
import '../../../core/config/app_config.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/offline/offline_models.dart';
import '../data/sos_api.dart';
import '../../../core/l10n/l10n.dart';
import '../domain/sos_position.dart';
import '../../../core/constants/app_theme.dart';

class SosScreen extends ConsumerStatefulWidget {
  const SosScreen({super.key});

  @override
  ConsumerState<SosScreen> createState() => _SosScreenState();
}

class _SosScreenState extends ConsumerState<SosScreen> {
  bool _sending = false;
  SosSubmitResult? _last;
  Timer? _poll;
  String? _error;
  double? _lastLat;
  double? _lastLng;

  /// Best location we can get within a few seconds. An SOS must never wait
  /// on a cold GPS fix indoors: last-known first, then a 5 s live fix, then
  /// send without coordinates (the server still has the vehicle's GPS).
  Future<Position?> _quickPosition() async {
    try {
      var perm = await Geolocator.checkPermission();
      if (perm == LocationPermission.denied) {
        perm = await Geolocator.requestPermission()
            .timeout(const Duration(seconds: 10));
      }
      if (perm != LocationPermission.always &&
          perm != LocationPermission.whileInUse) {
        return null;
      }
      // A fresh fix, or a last-known one only if it is recent.
      return currentSosPosition();
    } catch (_) {
      return null;
    }
  }

  Future<void> _launch(Uri uri) async {
    try {
      await launchUrl(uri);
    } catch (_) {}
  }

  String get _smsBody {
    final where = (_lastLat != null && _lastLng != null)
        ? ' Location: https://maps.google.com/?q=$_lastLat,$_lastLng'
        : '';
    return 'SOS from SheikhGo driver app.$where';
  }

  @override
  void dispose() {
    _poll?.cancel();
    super.dispose();
  }

  Future<void> _triggerSos() async {
    if (_sending) return;
    final l10n = AppLocalizations.of(context);
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(l10n.sosSendTitle),
        content: Text(l10n.sosSendBody),
        actions: [
          TextButton(
              onPressed: () => Navigator.pop(ctx, false),
              child: Text(l10n.cancel)),
          FilledButton(
            style: FilledButton.styleFrom(
                backgroundColor: Colors.red, foregroundColor: Colors.white),
            onPressed: () => Navigator.pop(ctx, true),
            child: Text(l10n.sosSend),
          ),
        ],
      ),
    );
    if (ok != true) return;

    unawaited(HapticFeedback.heavyImpact());
    setState(() {
      _sending = true;
      _error = null;
    });

    try {
      final pos = await _quickPosition();
      final lat = pos?.latitude;
      final lng = pos?.longitude;
      _lastLat = lat;
      _lastLng = lng;

      final result =
          await ref.read(sosApiProvider).sendSos(latitude: lat, longitude: lng);
      if (!mounted) return;
      setState(() {
        _last = result;
        _sending = false;
      });
      _startPolling(result.id);
    } on OfflineQueuedException {
      if (!mounted) return;
      setState(() {
        _sending = false;
        _error = 'No connection. Your SOS is saved and will be sent the moment '
            'the phone is back online. Call for help directly below now.';
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _sending = false;
        _error =
            context.l10n.sosCouldNotReachServerCall(ErrorHandler.message(e));
      });
    }
  }

  void _startPolling(int sosId) {
    _poll?.cancel();
    _poll = Timer.periodic(const Duration(seconds: 15), (_) async {
      try {
        final st = await ref.read(sosApiProvider).fetchStatus(sosId);
        if (!mounted) return;
        setState(() {
          _last = SosSubmitResult(
            id: st.id,
            createdAt: _last?.createdAt ?? DateTime.now(),
            confirmationMessage:
                st.confirmationMessage ?? _last?.confirmationMessage,
            dispatchMode: _last?.dispatchMode,
            assignedTeamName: st.assignedTeamName ?? _last?.assignedTeamName,
            etaMinutes: st.etaMinutes ?? _last?.etaMinutes,
          );
        });
        if (st.status == 'Resolved') _poll?.cancel();
      } catch (_) {}
    });
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(l10n.sosTitle)),
      // SingleChildScrollView: the error-state column plus Call/SMS and the
      // "help is on the way" card together overflow small phones (320–360dp)
      // in portrait, especially with larger system font sizes.
      body: SingleChildScrollView(
        padding: const EdgeInsets.all(24),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(l10n.sosIntro, textAlign: TextAlign.center),
            const SizedBox(height: 32),
            Center(
              child: Semantics(
                button: true,
                label: l10n.sosSend,
                child: Material(
                  color: Colors.red.shade700,
                  shape: const CircleBorder(),
                  elevation: 6,
                  child: InkWell(
                    customBorder: const CircleBorder(),
                    onTap: _sending ? null : _triggerSos,
                    child: SizedBox(
                      width: 160,
                      height: 160,
                      child: Center(
                        child: _sending
                            ? const CircularProgressIndicator(
                                color: Colors.white)
                            : Text(
                                l10n.sosButton,
                                style: const TextStyle(
                                  color: Colors.white,
                                  fontSize: 36,
                                  fontWeight: FontWeight.bold,
                                ),
                              ),
                      ),
                    ),
                  ),
                ),
              ),
            ),
            if (_error != null) ...[
              const SizedBox(height: 24),
              Text(_error!,
                  style: TextStyle(color: Theme.of(context).colorScheme.error)),
            ],
            // Call / SMS fallbacks are always on screen, not only after
            // SOS failed. The Alerts & SOS video promises "one button";
            // when the network is weak, the one tap may spin for up to
            // 35 s before failing, and in a real emergency the driver
            // must not have to wait that long for an alternative.
            const SizedBox(height: 16),
            if (AppConfig.hasSupportPhone) ...[
              FilledButton.icon(
                style: FilledButton.styleFrom(
                  backgroundColor: Colors.red.shade700,
                  foregroundColor: Colors.white,
                  minimumSize: const Size.fromHeight(48),
                ),
                onPressed: () => _launch(
                    Uri(scheme: 'tel', path: AppConfig.supportPhone.trim())),
                icon: const Icon(Icons.call),
                label: Text(l10n.sosCallDispatch),
              ),
              const SizedBox(height: 8),
              OutlinedButton.icon(
                style: OutlinedButton.styleFrom(
                  minimumSize: const Size.fromHeight(48),
                ),
                // Encode by hand: Uri(queryParameters:) turns spaces into
                // '+', which several SMS apps show literally.
                onPressed: () => _launch(Uri.parse(
                  'sms:${AppConfig.supportPhone.trim()}'
                  '?body=${Uri.encodeComponent(_smsBody)}',
                )),
                icon: const Icon(Icons.sms_outlined),
                label: Text(l10n.sosTextDispatch),
              ),
              const SizedBox(height: 8),
            ],
            OutlinedButton.icon(
              style: OutlinedButton.styleFrom(
                minimumSize: const Size.fromHeight(48),
              ),
              onPressed: () => _launch(Uri(scheme: 'tel', path: '112')),
              icon: const Icon(Icons.local_hospital_outlined),
              label: Text(l10n.sosCallEmergency),
            ),
            if (_last != null) ...[
              const SizedBox(height: 32),
              Card(
                color: context.sg.on(Colors.green.shade50,
                    context.sg.success.withValues(alpha: 0.14)),
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(l10n.sosHelpOnTheWay,
                          style: const TextStyle(fontWeight: FontWeight.bold)),
                      if (_last!.confirmationMessage != null)
                        Text(_last!.confirmationMessage!),
                      if (_last!.assignedTeamName != null)
                        Text(l10n.sosTeam(_last!.assignedTeamName!)),
                      if (_last!.etaMinutes != null)
                        Text(l10n.sosEta(_last!.etaMinutes!)),
                    ],
                  ),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}
