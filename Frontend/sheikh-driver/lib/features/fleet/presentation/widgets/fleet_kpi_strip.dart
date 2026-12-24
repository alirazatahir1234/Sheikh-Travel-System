import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../../../../core/constants/app_theme.dart';
import '../../../../core/l10n/l10n.dart';
import '../../domain/fleet_models.dart';
import '../fleet_vehicle_filters.dart';

/// ERP live-map palette — keep in sync with sheikhgo-erp fleet-vehicle-marker.
Color fleetStatusColor(FleetTrackStatus status) => switch (status) {
      FleetTrackStatus.moving => const Color(0xFF2563EB),
      FleetTrackStatus.idle => const Color(0xFFF59E0B),
      FleetTrackStatus.parked => const Color(0xFF0E4B52),
      FleetTrackStatus.offline => const Color(0xFFDC2626),
      FleetTrackStatus.neverSeen => const Color(0xFF94A3B8),
      FleetTrackStatus.sos => const Color(0xFFDC2626),
      FleetTrackStatus.unknown => const Color(0xFF64748B),
    };

/// Live-map status filters: one scrollable pill row (All / Online / Moving /
/// Idle / Parked / Offline [/ Unknown / SOS]) — counts always reconcile with
/// the roster rows; tap filters, tap again clears.
class FleetKpiStrip extends StatelessWidget {
  const FleetKpiStrip({
    super.key,
    required this.kpis,
    required this.selected,
    required this.onSelect,
  });

  final GpsFleetStatusKpis kpis;
  final FleetStatusFilterOption selected;
  final ValueChanged<FleetStatusFilterOption> onSelect;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final chips = <_KpiChipData>[
      if (kpis.sos > 0)
        _KpiChipData(
          'SOS',
          kpis.sos,
          FleetStatusFilterOption.online,
          fleetStatusColor(FleetTrackStatus.sos),
        ),
      _KpiChipData(
        l10n.all,
        kpis.totalVehicles,
        FleetStatusFilterOption.all,
        const Color(0xFF0F172A),
      ),
      _KpiChipData(
        l10n.online,
        kpis.online,
        FleetStatusFilterOption.online,
        const Color(0xFF16A34A),
      ),
      _KpiChipData(
        l10n.moving,
        kpis.moving,
        FleetStatusFilterOption.moving,
        fleetStatusColor(FleetTrackStatus.moving),
      ),
      _KpiChipData(
        l10n.idle,
        kpis.idle,
        FleetStatusFilterOption.idle,
        fleetStatusColor(FleetTrackStatus.idle),
      ),
      _KpiChipData(
        l10n.parked,
        kpis.parked,
        FleetStatusFilterOption.parked,
        fleetStatusColor(FleetTrackStatus.parked),
      ),
      // Never-seen folds into Offline so the row always sums to All.
      _KpiChipData(
        l10n.offline,
        kpis.offline + kpis.neverSeen,
        FleetStatusFilterOption.offline,
        fleetStatusColor(FleetTrackStatus.offline),
      ),
      if (kpis.unknown > 0)
        _KpiChipData(
          l10n.online,
          kpis.unknown,
          FleetStatusFilterOption.unknown,
          fleetStatusColor(FleetTrackStatus.unknown),
        ),
    ];

    return SingleChildScrollView(
      scrollDirection: Axis.horizontal,
      padding: const EdgeInsets.symmetric(horizontal: 16),
      child: Row(
        children: [
          for (var i = 0; i < chips.length; i++) ...[
            if (i > 0) const SizedBox(width: 8),
            _KpiChip(
              data: chips[i],
              active: chips[i].filter == selected,
              onTap: () => onSelect(chips[i].filter),
            ),
          ],
        ],
      ),
    );
  }
}

class _KpiChip extends StatelessWidget {
  const _KpiChip({
    required this.data,
    required this.active,
    required this.onTap,
  });

  final _KpiChipData data;
  final bool active;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final sg = context.sg;
    final bg = active ? sg.textPrimary : sg.card;
    final fg = active ? sg.card : sg.textSecondary;
    final tone = active ? data.color : sg.ink(data.color);
    return Material(
      color: bg,
      shape: StadiumBorder(
        side: BorderSide(color: active ? sg.textPrimary : sg.border),
      ),
      child: InkWell(
        customBorder: const StadiumBorder(),
        onTap: () {
          // Immediate feedback: taps were previously easy to miss.
          unawaited(HapticFeedback.selectionClick());
          onTap();
        },
        child: ConstrainedBox(
          constraints: const BoxConstraints(minHeight: 44),
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Container(
                  width: 8,
                  height: 8,
                  decoration: BoxDecoration(
                    color: tone,
                    shape: BoxShape.circle,
                  ),
                ),
                const SizedBox(width: 6),
                Text(
                  data.label,
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                    height: 1.15,
                    color: fg,
                    fontFamily: 'PlusJakartaSans',
                  ),
                ),
                const SizedBox(width: 6),
                Text(
                  '${data.value}',
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w800,
                    height: 1.15,
                    color: active ? sg.card : tone,
                    fontFamily: 'PlusJakartaSans',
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

class _KpiChipData {
  const _KpiChipData(this.label, this.value, this.filter, this.color);
  final String label;
  final int value;
  final FleetStatusFilterOption filter;
  final Color color;
}

class FleetOpsSummaryRow extends StatelessWidget {
  const FleetOpsSummaryRow({super.key, required this.ops});
  final FleetOpsDashboard ops;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 0, 16, 8),
      child: Row(
        children: [
          // Backend: Vehicles.Status IN (1,2) — fleet inventory, not GPS online.
          _MiniStat(label: 'In service', value: '${ops.activeVehicles}'),
          _MiniStat(label: 'Drivers on duty', value: '${ops.driversOnDuty}'),
          _MiniStat(label: 'Maintenance', value: '${ops.maintenanceDue}'),
          _MiniStat(
            label: 'Critical alerts',
            value: '${ops.complianceAlerts}',
            warn: ops.complianceAlerts > 0,
          ),
        ],
      ),
    );
  }
}

class _MiniStat extends StatelessWidget {
  const _MiniStat({
    required this.label,
    required this.value,
    this.warn = false,
  });
  final String label;
  final String value;
  final bool warn;

  @override
  Widget build(BuildContext context) {
    return Expanded(
      child: Column(
        children: [
          Text(
            value,
            style: TextStyle(
              fontSize: 16,
              fontWeight: FontWeight.w800,
              color: warn ? context.sg.danger : context.sg.textPrimary,
            ),
          ),
          Text(
            label,
            textAlign: TextAlign.center,
            maxLines: 2,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(fontSize: 11, color: context.sg.textMuted),
          ),
        ],
      ),
    );
  }
}
