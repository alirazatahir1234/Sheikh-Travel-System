import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:image_picker/image_picker.dart';
import 'package:permission_handler/permission_handler.dart';
import '../../core/l10n/l10n.dart';

/// Picks one image. When camera / photo access was refused the plugin throws;
/// that used to look like a dead button, so say why and offer the Settings page.
Future<XFile?> pickImageOrExplain(
  BuildContext context, {
  required ImageSource source,
  ImagePicker? picker,
  int? imageQuality,
  double? maxWidth,
  double? maxHeight,
}) async {
  try {
    return await (picker ?? ImagePicker()).pickImage(
      source: source,
      imageQuality: imageQuality,
      maxWidth: maxWidth,
      maxHeight: maxHeight,
    );
  } on PlatformException catch (e) {
    if (!context.mounted) return null;
    final denied = e.code.contains('access_denied') ||
        e.code.contains('access_restricted') ||
        e.code.contains('permission');
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(
          denied
              ? context.l10n.mediaAccessOff
              : context.l10n.cameraUnavailable(e.message ?? e.code),
        ),
        action: denied
            ? SnackBarAction(
                label: context.l10n.openAppSettings,
                onPressed: openAppSettings,
              )
            : null,
      ),
    );
    return null;
  }
}
