import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';
import '../../notifications/data/sms_alerts_api.dart';
import '../../notifications/domain/sms_alert_models.dart';

/// The "SMS alerts" switch in Settings: the user's own on/off switch for vehicle alert SMS,
/// the number they go to (last digits only), the one reason they cannot go out, and a test SMS.
/// Shows nothing when the status cannot be read (no permission, or an older server).
class SmsAlertsTile extends ConsumerStatefulWidget {
  const SmsAlertsTile({super.key, this.canSendTest = false});

  /// The test SMS needs Notification.Manage on the server; the button is hidden without it.
  final bool canSendTest;

  @override
  ConsumerState<SmsAlertsTile> createState() => _SmsAlertsTileState();
}

class _SmsAlertsTileState extends ConsumerState<SmsAlertsTile> {
  SmsAlertStatus? _status;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    unawaited(_load());
  }

  Future<void> _load() async {
    try {
      final status = await ref.read(smsAlertsApiProvider).status();
      if (mounted) setState(() => _status = status);
    } catch (_) {
      // Not readable for this user: the tile stays hidden.
    }
  }

  Future<void> _toggle(bool enabled) async {
    final before = _status;
    if (before == null || _busy) return;
    setState(() {
      _busy = true;
      _status = before.withUserSwitch(enabled);
    });
    try {
      await ref.read(smsAlertsApiProvider).setSmsEnabled(enabled);
      await _load();
    } catch (_) {
      if (!mounted) return;
      setState(() => _status = before);
      _say(context.l10n.smsAlertsCouldNotSave);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _sendTest() async {
    if (_busy) return;
    setState(() => _busy = true);
    final l10n = context.l10n;
    try {
      final result = await ref.read(smsAlertsApiProvider).sendTest();
      if (!mounted) return;
      final serverText = result.message?.trim() ?? '';
      _say(result.sent
          ? l10n.testSmsSent
          : (serverText.isEmpty ? l10n.testSmsNotSent : serverText));
    } catch (_) {
      if (mounted) _say(l10n.testSmsNotSent);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  void _say(String text) {
    ScaffoldMessenger.maybeOf(context)
        ?.showSnackBar(SnackBar(content: Text(text)));
  }

  String _subtitle(AppLocalizations l10n, SmsAlertStatus status) {
    if (!status.userSmsEnabled) return l10n.smsAlertsOff;
    switch (status.blockedReason) {
      case SmsBlockedReason.gatewayOff:
        return l10n.smsAlertsBlockedGateway;
      case SmsBlockedReason.companyOff:
        return l10n.smsAlertsBlockedCompany;
      case SmsBlockedReason.noPhone:
        return l10n.smsAlertsBlockedNoPhone;
      case SmsBlockedReason.invalidPhone:
        return l10n.smsAlertsBlockedInvalidPhone;
      case SmsBlockedReason.dailyLimit:
        return l10n.smsAlertsBlockedLimit;
      case SmsBlockedReason.other:
        final serverText = status.blockedMessage?.trim() ?? '';
        return serverText.isEmpty ? l10n.smsAlertsBlockedOther : serverText;
      case SmsBlockedReason.userOff:
      case null:
        final ending = status.phoneEnding;
        return ending.isEmpty
            ? l10n.smsAlertsOnNoNumber
            : l10n.smsAlertsOnTo(ending);
    }
  }

  @override
  Widget build(BuildContext context) {
    final status = _status;
    if (status == null) return const SizedBox.shrink();

    final l10n = context.l10n;
    final working = status.userSmsEnabled && !status.blockedByOthers;

    return Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        SwitchListTile(
          secondary: Icon(
            working ? Icons.sms_outlined : Icons.sms_failed_outlined,
            color: working ? AppColors.success : AppColors.warning,
          ),
          title: Text(l10n.smsAlerts),
          subtitle: Text(_subtitle(l10n, status)),
          value: status.userSmsEnabled,
          activeThumbColor: AppColors.primary,
          activeTrackColor: AppColors.primaryLight,
          onChanged: _busy ? null : _toggle,
        ),
        if (widget.canSendTest)
          Align(
            alignment: AlignmentDirectional.centerEnd,
            child: Padding(
              padding: const EdgeInsetsDirectional.only(end: 12),
              child: TextButton.icon(
                onPressed: (_busy || !working) ? null : _sendTest,
                icon: const Icon(Icons.send_outlined, size: 18),
                label: Text(l10n.sendTestSms),
              ),
            ),
          ),
      ],
    );
  }
}
