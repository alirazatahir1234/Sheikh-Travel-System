import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/navigation/fleet_nav_config.dart';
import '../../../features/alerts/presentation/owner_inbox_notifier.dart';
import '../../../features/auth/data/auth_repository.dart';
import '../../../features/notifications/presentation/notifications_notifier.dart';
import '../../../features/ai/presentation/widgets/ai_assistant_fab.dart';
import '../../../features/offline/presentation/offline_status_banner.dart';
import '../../../core/offline/offline_sync_service.dart';
import 'sg_ui.dart';
import '../../core/l10n/ui_text.dart';
import '../../core/l10n/l10n.dart';

class AppShell extends ConsumerWidget {
  const AppShell({super.key, required this.child});
  final Widget child;

  int _currentIndex(List<FleetNavTab> tabs, BuildContext context) {
    final loc = GoRouterState.of(context).uri.path;
    if (tabs.isEmpty) return 0;
    return FleetNavConfig.indexForLocation(tabs, loc).clamp(0, tabs.length - 1);
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final session = ref.watch(fleetSessionProvider);
    final tabs = FleetNavConfig.visibleTabs(session);
    final idx = tabs.isEmpty
        ? 0
        : _currentIndex(tabs, context).clamp(0, tabs.length - 1);

    // Keep sync services alive without rebuilding the whole shell on every tick.
    ref.listen(offlineSyncProvider, (_, __) {});
    ref.listen(offlinePendingCountProvider, (_, __) {});

    final uri = GoRouterState.of(context).uri;
    final loc = uri.path;
    // Immersive GPS trip history / playback and the full-screen AI chat —
    // hide shell tab bar.
    final aiChatOpen = loc == '/ai/chat' ||
        (loc == '/ai' && (uri.queryParameters['q'] ?? '').trim().isNotEmpty);
    final hideBottomNav =
        RegExp(r'^/fleet/vehicles/\d+/history').hasMatch(loc) || aiChatOpen;
    final showAiFab = (session?.canSeeAiTab ?? false) &&
        // Owners open it from Home and Menu; a bubble covers their buttons.
        !(session?.isOwnerTracking ?? false) &&
        !loc.startsWith('/ai') &&
        !hideBottomNav;

    final shell = Scaffold(
      body: Stack(
        children: [
          Column(
            children: [
              const OfflineStatusBanner(),
              Expanded(child: child),
            ],
          ),
          // Draggable: the user parks it left / right, at any height, so it
          // never has to sit on top of the content they are using.
          if (showAiFab)
            const Positioned.fill(child: DraggableAiAssistantBubble()),
        ],
      ),
      bottomNavigationBar: tabs.isEmpty || hideBottomNav
          ? null
          : _ShellBottomBar(tabs: tabs, currentIndex: idx),
    );
    if (!(session?.isOwnerTracking ?? false)) return shell;
    return _OwnerFrame(loc: loc, child: shell);
  }
}

/// Back on a bottom tab goes to Home first, and only from Home out of the app.
/// The router asks this one only when the tab itself has nothing to close.
///
/// Also checks the to-do list again when the owner returns from a page where
/// something on it can be dealt with.
class _OwnerFrame extends ConsumerStatefulWidget {
  const _OwnerFrame({required this.loc, required this.child});

  final String loc;
  final Widget child;

  @override
  ConsumerState<_OwnerFrame> createState() => _OwnerFrameState();
}

class _OwnerFrameState extends ConsumerState<_OwnerFrame> {
  static final _settles = RegExp(
    '^/(alerts/|documents|fleet/maintenance|fleet/vehicles/|guardian-ai'
    '|notifications)',
  );

  @override
  void didUpdateWidget(_OwnerFrame old) {
    super.didUpdateWidget(old);
    if (_settles.hasMatch(old.loc) && !_settles.hasMatch(widget.loc)) {
      scheduleMicrotask(() {
        if (mounted) ref.read(ownerInboxProvider.notifier).refresh().ignore();
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final enabled = widget.loc != '/dashboard';
    return PopScope(
      canPop: !enabled,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) context.go('/dashboard');
      },
      // New Androids are told beforehand who handles Back. The tab says
      // "nobody" when it has one page; without this the app would close.
      child: NotificationListener<NavigationNotification>(
        onNotification: (n) {
          if (!enabled || n.canHandlePop) return false;
          const NavigationNotification(canHandlePop: true).dispatch(context);
          return true;
        },
        child: widget.child,
      ),
    );
  }
}

/// Isolated so unread badge updates rebuild only the tab bar, not the shell body.
class _ShellBottomBar extends ConsumerWidget {
  const _ShellBottomBar({
    required this.tabs,
    required this.currentIndex,
  });

  final List<FleetNavTab> tabs;
  final int currentIndex;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final unread = ref.watch(unreadNotificationsCountProvider).valueOrNull ?? 0;
    final isOwner = ref.watch(
      fleetSessionProvider.select((s) => s?.isOwnerTracking ?? false),
    );
    // The same number as the owner's Home and Alerts screens.
    final toDo = isOwner && tabs.any((t) => t.id == 'alerts')
        ? ref.watch(ownerInboxProvider.select((s) => s.count))
        : 0;
    int badge(FleetNavTab tab) => switch (tab.id) {
          'notifications' => unread,
          'alerts' => toDo,
          _ => 0,
        };

    final p = context.sg;
    return Container(
      decoration: BoxDecoration(
        color: p.navBar,
        boxShadow: AppShadows.nav,
        border: Border(top: BorderSide(color: p.border.withValues(alpha: 0.7))),
      ),
      child: SafeArea(
        child: BottomNavigationBar(
          currentIndex: currentIndex,
          type: BottomNavigationBarType.fixed,
          backgroundColor: p.navBar,
          onTap: (i) {
            final target = tabs[i].path;
            final loc = GoRouterState.of(context).uri.path;
            // Re-tapping the active tab pops to its root (e.g. driver detail →
            // drivers list). Never use a bare `go` that can bounce nested
            // `/more/drivers/:id` routes onto the More hub.
            if (loc == target || loc.startsWith('$target/')) {
              if (loc != target) context.go(target);
              return;
            }
            context.go(target);
          },
          items: [
            for (final tab in tabs)
              BottomNavigationBarItem(
                icon: _TabIcon(tab: tab, badge: badge(tab), active: false),
                activeIcon: _TabIcon(tab: tab, badge: badge(tab), active: true),
                label: trUi(context.l10n, tab.label),
              ),
          ],
        ),
      ),
    );
  }
}

class _TabIcon extends StatelessWidget {
  const _TabIcon({
    required this.tab,
    required this.badge,
    required this.active,
  });

  final FleetNavTab tab;

  /// Number on the icon; 0 shows none.
  final int badge;
  final bool active;

  @override
  Widget build(BuildContext context) {
    // Overview header already shows the unread bell — avoid a duplicate 99+
    // on More for fleet-management shells. Drivers with a Notifications tab
    // still get the badge there.
    final showBadge = badge > 0;
    final icon = Icon(
      active ? tab.activeIcon : tab.icon,
      size: 22,
      color: active ? Colors.white : null,
    );

    // Stack + Opacity (not Material Badge / conditional Positioned) — toggling
    // Badge widgets mid-frame dirties ParentData and loops
    // semantics.parentDataDirty assertions.
    final isOverflowCount = badge > 99;
    return Semantics(
      label: !showBadge
          ? null
          : tab.id == 'alerts'
              ? context.l10n.owToDoCount(isOverflowCount ? '99+' : '$badge')
              : unreadSemanticsLabel(badge),
      child: SizedBox(
        width: 40,
        height: 32,
        child: Stack(
          clipBehavior: Clip.none,
          alignment: Alignment.center,
          children: [
            if (active)
              Container(
                width: 36,
                height: 28,
                decoration: BoxDecoration(
                  // primaryDark: white icon at 5.5:1 (primary was 3.7:1).
                  color: AppColors.primaryDark,
                  borderRadius: BorderRadius.circular(10),
                ),
              ),
            icon,
            Positioned(
              // Sit outside the glyph so "99+" never covers the More icon.
              right: -6,
              top: -6,
              child: ExcludeSemantics(
                  child: IgnorePointer(
                child: Opacity(
                  opacity: showBadge ? 1 : 0,
                  child: Container(
                    constraints: BoxConstraints(
                      minWidth: isOverflowCount ? 22 : 16,
                    ),
                    padding: EdgeInsets.symmetric(
                      horizontal: isOverflowCount ? 3 : 4,
                      vertical: 1,
                    ),
                    decoration: BoxDecoration(
                      color: AppColors.error,
                      borderRadius: BorderRadius.circular(8),
                    ),
                    child: Text(
                      isOverflowCount ? '99+' : '$badge',
                      textAlign: TextAlign.center,
                      style: TextStyle(
                        color: Colors.white,
                        fontSize: isOverflowCount ? 9 : 10,
                        fontWeight: FontWeight.w700,
                        height: 1.2,
                      ),
                    ),
                  ),
                ),
              )),
            ),
          ],
        ),
      ),
    );
  }
}
