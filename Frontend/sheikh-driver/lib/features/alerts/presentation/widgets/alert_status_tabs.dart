import 'package:flutter/material.dart';

import '../alerts_notifier.dart';
import 'fleet_alerts_colors.dart';
import '../../../../core/l10n/l10n.dart';
import '../../../../core/constants/app_theme.dart';

/// Active / Resolved segmented control (Fleet Alerts mockup).
class AlertStatusTabs extends StatelessWidget {
  const AlertStatusTabs({
    super.key,
    required this.selected,
    required this.activeCount,
    required this.resolvedCount,
    required this.onChanged,
    this.scopeLabel,
    this.datePreset,
    this.onDatePresetChanged,
  });

  final FleetAlertStatusTab selected;

  /// Already-formatted counts (e.g. "1", or "50+" when more pages remain).
  /// Null on the tab that is not open — its total is not loaded.
  final String? activeCount;
  final String? resolvedCount;
  final ValueChanged<FleetAlertStatusTab> onChanged;

  /// What window the counts cover, e.g. "Today" — without it a small number
  /// reads as the fleet's whole history.
  final String? scopeLabel;

  /// Current preset key (today / yesterday / last7 / last30 / all). When set
  /// along with [onDatePresetChanged], the scope label becomes a dropdown.
  final String? datePreset;
  final ValueChanged<String>? onDatePresetChanged;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 2, 16, 12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Container(
            padding: const EdgeInsets.all(4),
            decoration: BoxDecoration(
              color: FleetAlertsColors.of(context).mutedFill,
              borderRadius: BorderRadius.circular(14),
            ),
            child: Row(
              children: [
                Expanded(
                  child: _TabButton(
                    label: activeCount == null
                        ? context.l10n.active
                        : context.l10n.active2(activeCount!),
                    selected: selected == FleetAlertStatusTab.active,
                    onTap: () => onChanged(FleetAlertStatusTab.active),
                  ),
                ),
                Expanded(
                  child: _TabButton(
                    label: resolvedCount == null
                        ? context.l10n.resolved
                        : context.l10n.resolved2(resolvedCount!),
                    selected: selected == FleetAlertStatusTab.resolved,
                    onTap: () => onChanged(FleetAlertStatusTab.resolved),
                  ),
                ),
              ],
            ),
          ),
          if ((scopeLabel ?? '').isNotEmpty) ...[
            const SizedBox(height: 6),
            if (onDatePresetChanged != null)
              Align(
                alignment: AlignmentDirectional.centerStart,
                child: PopupMenuButton<String>(
                  tooltip: scopeLabel,
                  initialValue: datePreset,
                  onSelected: onDatePresetChanged,
                  itemBuilder: (_) => [
                    PopupMenuItem(
                        value: 'today',
                        child: Text(context.l10n.todayLabel)),
                    PopupMenuItem(
                        value: 'yesterday',
                        child: Text(context.l10n.yesterday)),
                    PopupMenuItem(
                        value: 'last7',
                        child: Text(context.l10n.last7Days)),
                    PopupMenuItem(
                        value: 'last30',
                        child: Text(context.l10n.last30Days)),
                    PopupMenuItem(
                        value: 'all',
                        child: Text(context.l10n.allTime)),
                  ],
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Text(
                        scopeLabel!,
                        style: TextStyle(
                          fontSize: 11,
                          fontWeight: FontWeight.w600,
                          color: context.sg.on(const Color(0xFF64748B),
                              context.sg.textSecondary),
                        ),
                      ),
                      const SizedBox(width: 2),
                      Icon(
                        Icons.arrow_drop_down,
                        size: 16,
                        color: context.sg.on(
                            const Color(0xFF64748B), context.sg.textSecondary),
                      ),
                    ],
                  ),
                ),
              )
            else
              Text(
                scopeLabel!,
                style: TextStyle(
                  fontSize: 11,
                  fontWeight: FontWeight.w600,
                  color: context.sg
                      .on(const Color(0xFF64748B), context.sg.textSecondary),
                ),
              ),
          ],
        ],
      ),
    );
  }
}

class _TabButton extends StatelessWidget {
  const _TabButton({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return AnimatedContainer(
      duration: const Duration(milliseconds: 180),
      curve: Curves.easeOut,
      child: Material(
        color: selected ? FleetAlertsColors.tealFill : Colors.transparent,
        borderRadius: BorderRadius.circular(11),
        elevation: selected ? 1 : 0,
        shadowColor: FleetAlertsColors.tealFill.withValues(alpha: 0.35),
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(11),
          child: Padding(
            padding: const EdgeInsets.symmetric(vertical: 12),
            child: Text(
              label,
              textAlign: TextAlign.center,
              style: TextStyle(
                fontSize: 14,
                fontWeight: FontWeight.w700,
                color: selected
                    ? Colors.white
                    : FleetAlertsColors.of(context).navy,
              ),
            ),
          ),
        ),
      ),
    );
  }
}
