import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../core/constants/app_theme.dart';
import '../../alerts/presentation/alerts_notifier.dart';
import '../../auth/data/auth_repository.dart';
import '../../../core/l10n/l10n.dart';

List<(String, String)> get _incidentTypes => [
      ('SOS', 'sos'),
      (L10n.current.tow, 'tow'),
      (L10n.current.powerCut, 'power_cut'),
      (L10n.current.lowBattery, 'low_battery'),
      (L10n.current.offline, 'gps_offline'),
      (L10n.current.overspeed, 'overspeed'),
    ];

class IncidentCenterScreen extends ConsumerWidget {
  const IncidentCenterScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: Text(context.l10n.incidentCenter)),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          Text(
            context.l10n.jumpToLiveAlertQueuesFiltered,
            style: TextStyle(color: context.sg.textSecondary),
          ),
          const SizedBox(height: 16),
          ..._incidentTypes.map(
            (t) => Card(
              child: ListTile(
                leading: const Icon(Icons.emergency_outlined),
                title: Text(t.$1),
                trailing: const Icon(Icons.chevron_right),
                onTap: () {
                  // The owner's Alerts screen has its own list to filter.
                  if (ref.read(fleetSessionProvider)?.isOwnerTracking ??
                      false) {
                    unawaited(context.push('/alerts?type=${t.$2}'));
                    return;
                  }
                  unawaited(
                      ref.read(alertsProvider.notifier).setEventType(t.$2));
                  unawaited(context.push('/alerts'));
                },
              ),
            ),
          ),
        ],
      ),
    );
  }
}
