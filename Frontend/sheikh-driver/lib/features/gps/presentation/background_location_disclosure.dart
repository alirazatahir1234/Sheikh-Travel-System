import 'package:flutter/material.dart';

import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';

/// Prominent in-app disclosure required by Play before requesting
/// “Allow all the time” / Always location for live trip tracking.
Future<bool> showBackgroundLocationDisclosure(BuildContext context) async {
  final result = await showDialog<bool>(
    context: context,
    barrierDismissible: false,
    builder: (ctx) => AlertDialog(
      title: Text(context.l10n.backgroundLocation),
      content: SingleChildScrollView(
        child: Text(
          context.l10n.sheikhgoTrackingCollectsYourPreciseLocation,
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(ctx, false),
          child: Text(context.l10n.notNow),
        ),
        FilledButton(
          onPressed: () => Navigator.pop(ctx, true),
          style: FilledButton.styleFrom(
              backgroundColor: AppColors.primary,
              foregroundColor: Colors.white),
          child: Text(context.l10n.continueLabel),
        ),
      ],
    ),
  );
  return result == true;
}
