import 'package:flutter/material.dart';

import '../../domain/alert_display.dart';
import 'fleet_alerts_colors.dart';
import '../../../../core/l10n/l10n.dart';

/// Horizontal Critical / Warning / Info filter chips with counts (Image B).
class AlertSeverityFilters extends StatelessWidget {
  const AlertSeverityFilters({
    super.key,
    required this.selected,
    required this.criticalCount,
    required this.warningCount,
    required this.infoCount,
    required this.onToggle,
  });

  final Set<AlertDisplaySeverity> selected;
  final int criticalCount;
  final int warningCount;
  final int infoCount;
  final ValueChanged<AlertDisplaySeverity> onToggle;

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      height: 42,
      child: ListView(
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsets.symmetric(horizontal: 16),
        children: [
          _SeverityChip(
            label: context.l10n.critical(criticalCount),
            color: FleetAlertsColors.of(context).critical,
            softBg: FleetAlertsColors.of(context).criticalSoft,
            icon: Icons.priority_high_rounded,
            selected: selected.contains(AlertDisplaySeverity.critical),
            onTap: () => onToggle(AlertDisplaySeverity.critical),
          ),
          _SeverityChip(
            label: context.l10n.warning(warningCount),
            color: FleetAlertsColors.of(context).warning,
            softBg: FleetAlertsColors.of(context).warningSoft,
            icon: Icons.warning_amber_rounded,
            selected: selected.contains(AlertDisplaySeverity.warning),
            onTap: () => onToggle(AlertDisplaySeverity.warning),
          ),
          _SeverityChip(
            label: context.l10n.info(infoCount),
            color: FleetAlertsColors.of(context).info,
            softBg: FleetAlertsColors.of(context).infoSoft,
            icon: Icons.info_rounded,
            selected: selected.contains(AlertDisplaySeverity.info),
            onTap: () => onToggle(AlertDisplaySeverity.info),
          ),
        ],
      ),
    );
  }
}

class _SeverityChip extends StatelessWidget {
  const _SeverityChip({
    required this.label,
    required this.color,
    required this.softBg,
    required this.icon,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final Color color;
  final Color softBg;
  final IconData icon;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsetsDirectional.only(end: 8),
      child: Material(
        color: softBg,
        borderRadius: BorderRadius.circular(22),
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(22),
          child: AnimatedContainer(
            duration: const Duration(milliseconds: 160),
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
            decoration: BoxDecoration(
              borderRadius: BorderRadius.circular(22),
              border: Border.all(
                color: color.withValues(alpha: selected ? 1 : 0.55),
                width: selected ? 1.8 : 1.2,
              ),
            ),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Icon(icon, size: 15, color: color),
                const SizedBox(width: 5),
                Text(
                  label,
                  style: TextStyle(
                    fontSize: 13,
                    fontWeight: FontWeight.w700,
                    color: color,
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
