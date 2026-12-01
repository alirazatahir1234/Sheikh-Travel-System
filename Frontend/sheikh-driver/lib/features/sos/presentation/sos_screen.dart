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
      final last = await Geolocator.getLastKnownPosition();
      try {
        final live = await Geolocator.getCurrentPosition(
          desiredAccuracy: LocationAccuracy.high,
          timeLimit: const Duration(seconds: 5),
        );
        return live;
      } catch (_) {
        return last;
      }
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
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Send SOS?'),
        content: const Text(
          'This alerts admin, fleet managers, and the nearest verified team with your live location.',
        ),
        actions: [
          TextButton(
              onPressed: () => Navigator.pop(ctx, false),
              child: const Text('Cancel')),
          FilledButton(
            style: FilledButton.styleFrom(backgroundColor: Colors.red),
            onPressed: () => Navigator.pop(ctx, true),
            child: const Text('Send SOS'),
          ),
        ],
      ),
    );
    if (ok != true) return;

    HapticFeedback.heavyImpact();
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
      // Don't poll when queued offline — the id is 0 and the server hasn't
      // seen it yet.
      if (!result.queuedOffline) _startPolling(result.id);
    } on OfflineQueuedException catch (e) {
      if (!mounted) return;
      setState(() {
        _sending = false;
        _last = SosSubmitResult(
          id: 0,
          createdAt: DateTime.now(),
          confirmationMessage: e.message,
          queuedOffline: true,
        );
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _sending = false;
        _error = 'SOS could not reach the server: ${ErrorHandler.message(e)} '
            'Call for help directly below.';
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
    return Scaffold(
      appBar: AppBar(title: const Text('Emergency SOS')),
      body: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            const Text(
              'Press only in a real emergency. Help is dispatched automatically with your GPS speed and recent route.',
              textAlign: TextAlign.center,
            ),
            const SizedBox(height: 32),
            Center(
              child: Semantics(
                button: true,
                label: 'Send SOS',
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
                            : const Text(
                                'SOS',
                                style: TextStyle(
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
              const SizedBox(height: 16),
              if (AppConfig.hasSupportPhone) ...[
                FilledButton.icon(
                  style: FilledButton.styleFrom(
                    backgroundColor: Colors.red.shade700,
                    minimumSize: const Size.fromHeight(48),
                  ),
                  onPressed: () => _launch(
                      Uri(scheme: 'tel', path: AppConfig.supportPhone.trim())),
                  icon: const Icon(Icons.call),
                  label: const Text('Call dispatch'),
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
                  label: const Text('Text dispatch my location'),
                ),
                const SizedBox(height: 8),
              ],
              OutlinedButton.icon(
                style: OutlinedButton.styleFrom(
                  minimumSize: const Size.fromHeight(48),
                ),
                onPressed: () => _launch(Uri(scheme: 'tel', path: '112')),
                icon: const Icon(Icons.local_hospital_outlined),
                label: const Text('Call emergency services (112)'),
              ),
            ],
            if (_last != null) ...[
              const SizedBox(height: 32),
              Card(
                color: Colors.green.shade50,
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      const Text('Help is on the way',
                          style: TextStyle(fontWeight: FontWeight.bold)),
                      if (_last!.confirmationMessage != null)
                        Text(_last!.confirmationMessage!),
                      if (_last!.assignedTeamName != null)
                        Text('Team: ${_last!.assignedTeamName}'),
                      if (_last!.etaMinutes != null)
                        Text('ETA: ~${_last!.etaMinutes} min'),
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
