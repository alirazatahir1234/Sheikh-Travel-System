import 'package:flutter/material.dart';

import '../../../../core/l10n/l10n.dart';
import '../../../../shared/widgets/sg_fit_text.dart';
import '../../../auth/domain/auth_models.dart';
import '../../../../core/constants/app_theme.dart';

/// True when [session] has the Alerts screen (same rule as the router's
/// `/alerts` redirect). Only then are alerts split out of the notifications.
bool canSeeAlertsFor(FleetSession? session) =>
    session != null &&
    !session.isDriverOnly &&
    session.hasPermission(FleetPermissions.gpsView);

enum NotificationCenterTab { alerts, notifications }

/// Alerts | Notifications switch of the Notification Center. Alerts need
/// action (acknowledge → resolve, escalate when ignored); notifications are
/// information (read / unread). The two lists are never mixed.
///
/// A badge is only drawn on the side you are NOT looking at: it answers
/// "what is waiting over there?". The side you are on counts itself in its
/// own tabs below, and two numbers for the same list read as a contradiction.
class NotificationCenterTabs extends StatelessWidget {
  const NotificationCenterTabs({
    super.key,
    required this.selected,
    required this.alertsCount,
    required this.notificationsCount,
    required this.onSelected,
    this.onDark = true,
  });

  final NotificationCenterTab selected;

  /// Alerts still waiting for someone; red badge when above zero.
  final int alertsCount;

  /// Unread notifications.
  final int notificationsCount;
  final ValueChanged<NotificationCenterTab> onSelected;

  /// True inside the teal header; false on a light page (Alerts screen).
  final bool onDark;

  static const _teal = Color(0xFF0E4B52);
  static const _red = Color(0xFFD92D20);

  @override
  Widget build(BuildContext context) {
    final track = onDark || context.sg.isDark
        ? Colors.white.withValues(alpha: 0.14)
        : const Color(0xFFE8EEF2);
    return Container(
      padding: const EdgeInsets.all(4),
      decoration: BoxDecoration(
        color: track,
        borderRadius: BorderRadius.circular(12),
      ),
      child: Row(
        children: [
          Expanded(
            child: _Segment(
              key: const ValueKey('nc-tab-alerts'),
              label: context.l10n.alerts,
              count: alertsCount,
              urgent: true,
              selected: selected == NotificationCenterTab.alerts,
              onDark: onDark,
              onTap: () => onSelected(NotificationCenterTab.alerts),
            ),
          ),
          const SizedBox(width: 4),
          Expanded(
            child: _Segment(
              key: const ValueKey('nc-tab-notifications'),
              label: context.l10n.notificationsSection,
              count: notificationsCount,
              urgent: false,
              selected: selected == NotificationCenterTab.notifications,
              onDark: onDark,
              onTap: () => onSelected(NotificationCenterTab.notifications),
            ),
          ),
        ],
      ),
    );
  }
}

class _Segment extends StatelessWidget {
  const _Segment({
    super.key,
    required this.label,
    required this.count,
    required this.urgent,
    required this.selected,
    required this.onDark,
    required this.onTap,
  });

  final String label;
  final int count;
  final bool urgent;
  final bool selected;
  final bool onDark;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final onDark = this.onDark || context.sg.isDark;
    final Color fg;
    if (selected) {
      fg = NotificationCenterTabs._teal;
    } else {
      fg = onDark
          ? Colors.white.withValues(alpha: 0.88)
          : NotificationCenterTabs._teal;
    }
    final Color badgeBg;
    if (urgent && count > 0) {
      badgeBg = NotificationCenterTabs._red;
    } else if (selected) {
      badgeBg = NotificationCenterTabs._teal;
    } else {
      badgeBg = onDark
          ? Colors.white.withValues(alpha: 0.22)
          : NotificationCenterTabs._teal.withValues(alpha: 0.7);
    }
    return Semantics(
      button: true,
      selected: selected,
      child: Material(
        color: selected ? Colors.white : Colors.transparent,
        borderRadius: BorderRadius.circular(9),
        child: InkWell(
          onTap: selected ? null : onTap,
          borderRadius: BorderRadius.circular(9),
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 44),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 10),
              child: Row(
                mainAxisAlignment: MainAxisAlignment.center,
                children: [
                  Flexible(
                    child: SgFitText(
                      child: Text(
                        label,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(
                          fontSize: 14,
                          fontWeight:
                              selected ? FontWeight.w700 : FontWeight.w600,
                          color: fg,
                        ),
                      ),
                    ),
                  ),
                  // Selected side: no badge — the list below is the count.
                  if (count > 0 && !selected) ...[
                    const SizedBox(width: 6),
                    Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 8,
                        vertical: 2,
                      ),
                      decoration: BoxDecoration(
                        color: badgeBg,
                        borderRadius: BorderRadius.circular(999),
                      ),
                      child: Text(
                        count > 99 ? '99+' : '$count',
                        style: const TextStyle(
                          fontSize: 11,
                          fontWeight: FontWeight.w700,
                          color: Colors.white,
                        ),
                      ),
                    ),
                  ],
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
