import 'package:flutter/material.dart';

import '../../../../core/constants/app_theme.dart';
import '../../../../core/l10n/l10n.dart';
import '../../../../shared/widgets/sg_fit_text.dart';
import '../../domain/fleet_models.dart';
import '../fleet_vehicle_filters.dart';
import 'fleet_kpi_strip.dart';
import 'live_status_dot.dart';

/// Fleet hub status chips (Figma "01 · Fleet — Vehicles"):
/// Online · Moving · Idle · Offline as four equal cards with a coloured dot.
/// Tap filters the list; tapping the active chip clears it (handled by
/// [FleetHubNotifier.setStatusFilter]). Parked / Unknown / Never seen / SOS
/// show as a second row of pills only when they have vehicles, so the
/// activity counts still add up to Online.
class FleetHubStatusRow extends StatelessWidget {
  const FleetHubStatusRow({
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
    final primary = <_ChipData>[
      _ChipData(l10n.online, kpis.online, FleetStatusFilterOption.online,
          kLiveOnlineGreen),
      _ChipData(l10n.moving, kpis.moving, FleetStatusFilterOption.moving,
          fleetStatusColor(FleetTrackStatus.moving)),
      _ChipData(l10n.idle, kpis.idle, FleetStatusFilterOption.idle,
          fleetStatusColor(FleetTrackStatus.idle)),
      // Never-seen trackers are not reporting either; the filter includes them.
      _ChipData(
          l10n.offline,
          kpis.offline + kpis.neverSeen,
          FleetStatusFilterOption.offline,
          fleetStatusColor(FleetTrackStatus.offline)),
    ];
    final secondary = <_ChipData>[
      if (kpis.sos > 0)
        _ChipData('SOS', kpis.sos, FleetStatusFilterOption.online,
            fleetStatusColor(FleetTrackStatus.sos)),
      if (kpis.parked > 0 || selected == FleetStatusFilterOption.parked)
        _ChipData(l10n.parked, kpis.parked, FleetStatusFilterOption.parked,
            fleetStatusColor(FleetTrackStatus.parked)),
      if (kpis.unknown > 0 || selected == FleetStatusFilterOption.unknown)
        _ChipData(l10n.online, kpis.unknown, FleetStatusFilterOption.unknown,
            fleetStatusColor(FleetTrackStatus.unknown)),
    ];

    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SgEqualHeightGrid(
            columns: 4,
            children: [
              for (final d in primary)
                _StatCard(
                  data: d,
                  active: d.filter == selected,
                  onTap: () => onSelect(d.filter),
                ),
            ],
          ),
          if (secondary.isNotEmpty) ...[
            const SizedBox(height: 8),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (final d in secondary)
                  _StatPill(
                    data: d,
                    // SOS shares the Online filter; only highlight real matches.
                    active: d.label != 'SOS' && d.filter == selected,
                    onTap: () => onSelect(d.filter),
                  ),
              ],
            ),
          ],
        ],
      ),
    );
  }
}

class _ChipData {
  const _ChipData(this.label, this.value, this.filter, this.color);
  final String label;
  final int value;
  final FleetStatusFilterOption filter;
  final Color color;
}

class _Dot extends StatelessWidget {
  const _Dot(this.color);
  final Color color;

  @override
  Widget build(BuildContext context) => Container(
        width: 6,
        height: 6,
        decoration: BoxDecoration(color: color, shape: BoxShape.circle),
      );
}

class _StatCard extends StatelessWidget {
  const _StatCard({
    required this.data,
    required this.active,
    required this.onTap,
  });

  final _ChipData data;
  final bool active;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final sg = context.sg;
    final tone = sg.ink(data.color);
    return Semantics(
      button: true,
      selected: active,
      label: '${data.value} ${data.label}',
      excludeSemantics: true,
      child: Material(
        color: active ? tone.withValues(alpha: 0.12) : sg.card,
        borderRadius: BorderRadius.circular(AppRadii.md),
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(AppRadii.md),
          child: Container(
            width: double.infinity,
            padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 10),
            decoration: BoxDecoration(
              borderRadius: BorderRadius.circular(AppRadii.md),
              border: Border.all(
                color: active ? tone.withValues(alpha: 0.55) : sg.border,
                width: active ? 1.4 : 1,
              ),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  '${data.value}',
                  style: TextStyle(
                    fontSize: 18,
                    fontWeight: FontWeight.w800,
                    height: 1.15,
                    color: tone,
                  ),
                ),
                const SizedBox(height: 3),
                Row(
                  children: [
                    _Dot(tone),
                    const SizedBox(width: 5),
                    Expanded(
                      child: SgFitText(
                        child: Text(
                          data.label,
                          // "Idle" is four words in Urdu.
                          maxLines: 3,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(
                            fontSize: 10.5,
                            fontWeight: FontWeight.w600,
                            color: sg.textSecondary,
                          ),
                        ),
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _StatPill extends StatelessWidget {
  const _StatPill({
    required this.data,
    required this.active,
    required this.onTap,
  });

  final _ChipData data;
  final bool active;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final sg = context.sg;
    final tone = sg.ink(data.color);
    return Material(
      color: active ? tone.withValues(alpha: 0.12) : sg.card,
      borderRadius: BorderRadius.circular(AppRadii.pill),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(AppRadii.pill),
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(AppRadii.pill),
            border: Border.all(
              color: active ? tone.withValues(alpha: 0.55) : sg.border,
            ),
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              _Dot(tone),
              const SizedBox(width: 6),
              Text(
                '${data.label} ${data.value}',
                style: TextStyle(
                  fontSize: 11.5,
                  fontWeight: FontWeight.w700,
                  color: sg.textSecondary,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
