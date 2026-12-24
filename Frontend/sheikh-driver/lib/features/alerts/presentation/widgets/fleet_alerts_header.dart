import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import 'fleet_alerts_colors.dart';
import '../../../../core/l10n/l10n.dart';

class FleetAlertsHeader extends StatelessWidget {
  const FleetAlertsHeader({
    super.key,
    required this.companyName,
    required this.vehicleCount,
    required this.unreadNotifications,
    required this.onBell,
  });

  final String companyName;
  final int vehicleCount;
  final int unreadNotifications;
  final VoidCallback onBell;

  @override
  Widget build(BuildContext context) {
    final canPop = GoRouter.of(context).canPop();
    return Padding(
      padding: const EdgeInsets.fromLTRB(8, 4, 8, 6),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (canPop)
                IconButton(
                  tooltip: context.l10n.back,
                  onPressed: () => context.pop(),
                  icon: const Icon(Icons.arrow_back_ios_new_rounded, size: 18),
                  color: FleetAlertsColors.of(context).navy,
                )
              else
                const SizedBox(width: 12),
              Expanded(
                child: Padding(
                  padding: EdgeInsets.only(
                    left: canPop ? 0 : 4,
                    top: 10,
                    right: 4,
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        context.l10n.fleetAlerts,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(
                          fontSize: 26,
                          fontWeight: FontWeight.w800,
                          color: FleetAlertsColors.of(context).navy,
                          height: 1.1,
                          letterSpacing: -0.4,
                        ),
                      ),
                      const SizedBox(height: 4),
                      Text(
                        context.l10n.vehicles3(companyName, vehicleCount),
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(
                          fontSize: 13,
                          color: FleetAlertsColors.of(context).secondary,
                          fontWeight: FontWeight.w500,
                        ),
                      ),
                    ],
                  ),
                ),
              ),
              IconButton(
                tooltip: context.l10n.notificationsSection,
                onPressed: onBell,
                // Stack + Opacity — Material Badge mid-frame toggles dirty
                // ParentData and can blank the alerts body (see AppShell).
                icon: SizedBox(
                  width: 28,
                  height: 28,
                  child: Stack(
                    clipBehavior: Clip.none,
                    alignment: Alignment.center,
                    children: [
                      Icon(
                        Icons.notifications_none_rounded,
                        color: FleetAlertsColors.of(context).navy,
                      ),
                      Positioned(
                        right: 0,
                        top: 0,
                        child: IgnorePointer(
                          child: Opacity(
                            opacity: unreadNotifications > 0 ? 1 : 0,
                            child: Container(
                              width: 8,
                              height: 8,
                              decoration: BoxDecoration(
                                color: FleetAlertsColors.of(context).critical,
                                shape: BoxShape.circle,
                              ),
                            ),
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}
