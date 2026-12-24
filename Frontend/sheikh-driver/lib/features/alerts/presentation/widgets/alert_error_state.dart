import 'package:flutter/material.dart';

import '../../../../core/errors/error_handler.dart';
import 'fleet_alerts_colors.dart';
import '../../../../core/l10n/l10n.dart';

class AlertErrorState extends StatelessWidget {
  const AlertErrorState({
    super.key,
    required this.onRetry,
    this.retrying = false,
    this.error,
  });

  final VoidCallback onRetry;
  final bool retrying;
  final Object? error;

  @override
  Widget build(BuildContext context) {
    final kind = ErrorHandler.classify(error);
    final (title, subtitle) = switch (kind) {
      ApiErrorKind.unauthorized => (
          context.l10n.sessionExpired2,
          ErrorHandler.message(error!),
        ),
      ApiErrorKind.forbidden => (
          context.l10n.accessRestricted,
          ErrorHandler.message(error!),
        ),
      _ => (
          context.l10n.couldnTLoadAlerts,
          context.l10n.weCouldnTFetchLatestAlerts,
        ),
    };

    return Center(
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(32, 24, 32, 40),
        child: Column(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            const _ErrorCloud(),
            const SizedBox(height: 22),
            Text(
              title,
              textAlign: TextAlign.center,
              style: TextStyle(
                fontSize: 22,
                fontWeight: FontWeight.w800,
                color: FleetAlertsColors.of(context).navy,
              ),
            ),
            const SizedBox(height: 8),
            Text(
              subtitle,
              textAlign: TextAlign.center,
              style: TextStyle(
                fontSize: 14,
                height: 1.45,
                color: FleetAlertsColors.of(context).secondary,
              ),
            ),
            const SizedBox(height: 24),
            SizedBox(
              width: double.infinity,
              child: FilledButton.icon(
                onPressed: retrying ? null : onRetry,
                icon: retrying
                    ? const SizedBox(
                        width: 18,
                        height: 18,
                        child: CircularProgressIndicator(
                          strokeWidth: 2,
                          color: Colors.white,
                        ),
                      )
                    : const Icon(Icons.refresh_rounded),
                label:
                    Text(retrying ? context.l10n.retrying : context.l10n.retry),
                style: FilledButton.styleFrom(
                  backgroundColor: FleetAlertsColors.tealFill,
                  foregroundColor: Colors.white,
                  disabledBackgroundColor:
                      FleetAlertsColors.tealFill.withValues(alpha: 0.7),
                  padding: const EdgeInsets.symmetric(vertical: 15),
                  shape: RoundedRectangleBorder(
                    borderRadius: BorderRadius.circular(14),
                  ),
                  textStyle: const TextStyle(
                    fontSize: 15,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// Soft cloud with red no-wifi + notification dot (Image A error).
class _ErrorCloud extends StatelessWidget {
  const _ErrorCloud();

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: 140,
      height: 110,
      child: Stack(
        alignment: Alignment.center,
        children: [
          Positioned(
            top: 10,
            child: Container(
              width: 124,
              height: 76,
              decoration: BoxDecoration(
                color: FleetAlertsColors.of(context).mutedFill,
                borderRadius: BorderRadius.circular(42),
              ),
            ),
          ),
          Positioned(
            top: 28,
            child: Icon(
              Icons.wifi_off_rounded,
              size: 42,
              color: FleetAlertsColors.of(context).critical,
            ),
          ),
          Positioned(
            top: 18,
            right: 28,
            child: Container(
              width: 14,
              height: 14,
              decoration: BoxDecoration(
                color: FleetAlertsColors.of(context).critical,
                shape: BoxShape.circle,
                border: Border.all(
                    color: FleetAlertsColors.of(context).card, width: 2),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
