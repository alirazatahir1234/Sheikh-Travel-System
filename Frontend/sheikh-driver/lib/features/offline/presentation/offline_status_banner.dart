import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/offline/connectivity_provider.dart';
import '../../../core/offline/offline_sync_service.dart';
import '../../gps/presentation/gps_backlog_provider.dart';
import '../../gps/services/background_gps_tracker.dart';
import '../../../core/l10n/l10n.dart';

/// The strip above [child]. While it is there it takes the room behind the
/// phone's clock; without it [child] does.
class OfflineStatusFrame extends ConsumerWidget {
  const OfflineStatusFrame({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final shown = !ref.watch(isOnlineProvider) ||
        ref.watch(offlinePendingCountProvider.select((n) => n > 0)) ||
        ref.watch(gpsBacklogCountProvider.select((n) => n > 0));
    return Column(
      children: [
        const OfflineStatusBanner(),
        Expanded(
          child: MediaQuery.removePadding(
            context: context,
            removeTop: shown,
            child: child,
          ),
        ),
      ],
    );
  }
}

/// Compact status strip: offline warning and/or pending sync count.
class OfflineStatusBanner extends ConsumerWidget {
  const OfflineStatusBanner({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = Localizations.of<AppLocalizations>(context, AppLocalizations);
    final online = ref.watch(isOnlineProvider);
    final pending = ref.watch(offlinePendingCountProvider);
    final gpsQueued = ref.watch(gpsBacklogCountProvider);
    if (online && pending == 0 && gpsQueued == 0) {
      return const SizedBox.shrink();
    }

    final color = online ? AppColors.accent : AppColors.warning;
    final parts = <String>[
      if (!online) l10n?.offlineBannerOffline ?? 'You are offline',
      if (!online && pending > 0)
        l10n?.offlineBannerQueued(pending) ?? '$pending queued',
      if (online && pending > 0)
        l10n?.offlineBannerPending(pending) ??
            '$pending action(s) waiting to sync',
      if (gpsQueued > 0)
        l10n?.offlineBannerGpsQueued(gpsQueued) ??
            '$gpsQueued GPS point(s) waiting to upload',
    ];
    final text = parts.join(' · ');

    return Material(
      color: color,
      child: InkWell(
        onTap: () => context.push('/offline-queue'),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8) +
              EdgeInsets.only(top: MediaQuery.paddingOf(context).top),
          child: Row(
            children: [
              Icon(
                online ? Icons.sync : Icons.cloud_off,
                color: Colors.white,
                size: 18,
              ),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  text,
                  style: const TextStyle(
                    color: Colors.white,
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                  ),
                ),
              ),
              if (online && (pending > 0 || gpsQueued > 0))
                TextButton(
                  onPressed: () {
                    if (pending > 0) {
                      unawaited(ref.read(offlineSyncProvider).syncNow());
                    }
                    if (gpsQueued > 0) {
                      unawaited(BackgroundGpsTracker.instance.drainNow());
                    }
                  },
                  style: TextButton.styleFrom(
                    foregroundColor: Colors.white,
                    visualDensity: VisualDensity.compact,
                  ),
                  child: Text(l10n?.sync ?? context.l10n.sync),
                ),
              const Icon(Icons.chevron_right, color: Colors.white70, size: 18),
            ],
          ),
        ),
      ),
    );
  }
}
