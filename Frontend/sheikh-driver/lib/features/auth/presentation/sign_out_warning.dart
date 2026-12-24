import 'package:flutter/material.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_en.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/offline/offline_outbox.dart';
import '../../gps/services/location_queue.dart';

/// Extra line for the sign-out dialog when this phone still holds unsynced
/// work. Sign-out deletes it (shared-phone safety), so the driver gets a
/// chance to reconnect first. Returns null when nothing is pending.
String? unsyncedSignOutWarning() {
  final ops = OfflineOutbox.length;
  final points = LocationQueue.length;
  if (ops == 0 && points == 0) return null;
  final parts = <String>[
    if (ops > 0) '$ops queued ${ops == 1 ? 'action' : 'actions'}',
    if (points > 0) '$points GPS ${points == 1 ? 'point' : 'points'}',
  ];
  final verb = (ops + points) == 1 ? 'has' : 'have';
  return '${parts.join(' and ')} $verb not synced yet. Signing out deletes '
      'them from this phone. Go online and wait for sync to keep them.';
}

/// For sign-out buttons that sign out in one tap (paused account, app
/// lock): when unsynced work would be deleted, asks first with the same
/// dialog Settings shows. Returns true when sign-out may go ahead — at once
/// when nothing is pending.
Future<bool> confirmSignOutIfUnsynced(BuildContext context) async {
  final unsynced = unsyncedSignOutWarning();
  if (unsynced == null) return true;
  final l10n = Localizations.of<AppLocalizations>(context, AppLocalizations) ??
      AppLocalizationsEn();
  final confirmed = await showDialog<bool>(
    context: context,
    builder: (dialogContext) => AlertDialog(
      title: Text(l10n.signOutConfirmTitle),
      content: Text('${l10n.signOutConfirmBody}\n\n$unsynced'),
      actions: [
        TextButton(
          key: const Key('sign-out-warning-cancel'),
          onPressed: () => Navigator.of(dialogContext).pop(false),
          child: Text(l10n.cancel),
        ),
        FilledButton(
          key: const Key('sign-out-warning-confirm'),
          onPressed: () => Navigator.of(dialogContext).pop(true),
          style: FilledButton.styleFrom(
              backgroundColor: AppColors.error, foregroundColor: Colors.white),
          child: Text(l10n.signOut),
        ),
      ],
    ),
  );
  return confirmed == true;
}
