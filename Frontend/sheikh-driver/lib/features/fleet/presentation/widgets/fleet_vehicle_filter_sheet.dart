import 'package:flutter/material.dart';
import '../../../../core/constants/app_theme.dart';
import '../fleet_vehicle_filters.dart';
import '../../../../core/l10n/l10n.dart';

/// Bottom sheet: Status / Ignition / Signal / Driver / Alerts + Clear | Apply.
Future<FleetVehicleFilters?> showFleetVehicleFilterSheet(
  BuildContext context, {
  required FleetVehicleFilters initial,
}) {
  return showModalBottomSheet<FleetVehicleFilters>(
    context: context,
    isScrollControlled: true,
    backgroundColor: context.sg.card,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(18)),
    ),
    builder: (ctx) => _FleetFilterSheet(initial: initial),
  );
}

class _FleetFilterSheet extends StatefulWidget {
  const _FleetFilterSheet({required this.initial});

  final FleetVehicleFilters initial;

  @override
  State<_FleetFilterSheet> createState() => _FleetFilterSheetState();
}

class _FleetFilterSheetState extends State<_FleetFilterSheet> {
  late FleetVehicleFilters _draft;

  @override
  void initState() {
    super.initState();
    _draft = widget.initial;
  }

  @override
  Widget build(BuildContext context) {
    final bottom = MediaQuery.paddingOf(context).bottom;
    return Padding(
      padding: EdgeInsets.fromLTRB(16, 10, 16, 12 + bottom),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Center(
            child: Container(
              width: 40,
              height: 4,
              decoration: BoxDecoration(
                color: context.sg.border,
                borderRadius: BorderRadius.circular(4),
              ),
            ),
          ),
          const SizedBox(height: 12),
          Text(
            context.l10n.filterVehicles,
            style: TextStyle(
              fontSize: 18,
              fontWeight: FontWeight.w800,
              color: context.sg.textPrimary,
            ),
          ),
          const SizedBox(height: 14),
          ConstrainedBox(
            constraints: BoxConstraints(
              maxHeight: MediaQuery.sizeOf(context).height * 0.62,
            ),
            child: SingleChildScrollView(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  _Section(
                    title: context.l10n.status,
                    child: Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        for (final o in FleetStatusFilterOption.values)
                          _Chip(
                            label: _statusLabel(o),
                            selected: _draft.status == o,
                            onTap: () => setState(
                              () => _draft = _draft.copyWith(status: o),
                            ),
                          ),
                      ],
                    ),
                  ),
                  _Section(
                    title: context.l10n.ignition,
                    child: Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        for (final o in FleetIgnitionFilter.values)
                          _Chip(
                            label: _ignitionLabel(o),
                            selected: _draft.ignition == o,
                            onTap: () => setState(
                              () => _draft = _draft.copyWith(ignition: o),
                            ),
                          ),
                      ],
                    ),
                  ),
                  _Section(
                    title: context.l10n.gpsSignal,
                    child: Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        for (final o in FleetSignalFilter.values)
                          _Chip(
                            label: _signalLabel(o),
                            selected: _draft.signal == o,
                            onTap: () => setState(
                              () => _draft = _draft.copyWith(signal: o),
                            ),
                          ),
                      ],
                    ),
                  ),
                  _Section(
                    title: context.l10n.driver,
                    child: Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        for (final o in FleetDriverFilter.values)
                          _Chip(
                            label: _driverLabel(o),
                            selected: _draft.driver == o,
                            onTap: () => setState(
                              () => _draft = _draft.copyWith(driver: o),
                            ),
                          ),
                      ],
                    ),
                  ),
                  _Section(
                    title: context.l10n.alerts,
                    child: Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        for (final o in FleetAlertFilter.values)
                          _Chip(
                            label: _alertLabel(o),
                            selected: _draft.alerts == o,
                            onTap: () => setState(
                              () => _draft = _draft.copyWith(alerts: o),
                            ),
                          ),
                      ],
                    ),
                  ),
                ],
              ),
            ),
          ),
          const SizedBox(height: 12),
          Row(
            children: [
              Expanded(
                child: OutlinedButton(
                  onPressed: () =>
                      setState(() => _draft = FleetVehicleFilters.empty),
                  child: Text(context.l10n.clearAll),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: FilledButton(
                  onPressed: () => Navigator.pop(context, _draft),
                  child: Text(context.l10n.apply),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }

  String _statusLabel(FleetStatusFilterOption o) => switch (o) {
        FleetStatusFilterOption.all => context.l10n.all,
        FleetStatusFilterOption.online => context.l10n.online,
        FleetStatusFilterOption.moving => context.l10n.moving,
        FleetStatusFilterOption.idle => context.l10n.idle,
        FleetStatusFilterOption.parked => context.l10n.parked,
        FleetStatusFilterOption.offline => context.l10n.offline,
        FleetStatusFilterOption.unknown => context.l10n.unknown,
      };

  String _ignitionLabel(FleetIgnitionFilter o) => switch (o) {
        FleetIgnitionFilter.all => context.l10n.all,
        FleetIgnitionFilter.on => 'ON',
        FleetIgnitionFilter.off => 'OFF',
        FleetIgnitionFilter.unknown => context.l10n.unknown,
      };

  String _signalLabel(FleetSignalFilter o) => switch (o) {
        FleetSignalFilter.all => context.l10n.all,
        FleetSignalFilter.good => context.l10n.good,
        FleetSignalFilter.weak => context.l10n.weak,
        FleetSignalFilter.offline => context.l10n.offline,
      };

  String _driverLabel(FleetDriverFilter o) => switch (o) {
        FleetDriverFilter.all => context.l10n.all,
        FleetDriverFilter.assigned => context.l10n.assigned,
        FleetDriverFilter.unassigned => context.l10n.unassigned,
      };

  String _alertLabel(FleetAlertFilter o) => switch (o) {
        FleetAlertFilter.all => context.l10n.all,
        FleetAlertFilter.withAlerts => context.l10n.withAlerts,
        FleetAlertFilter.noAlerts => context.l10n.noAlerts2,
      };
}

class _Section extends StatelessWidget {
  const _Section({required this.title, required this.child});

  final String title;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 14),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            title,
            style: TextStyle(
              fontSize: 13,
              fontWeight: FontWeight.w700,
              color: context.sg.textSecondary,
            ),
          ),
          const SizedBox(height: 8),
          child,
        ],
      ),
    );
  }
}

class _Chip extends StatelessWidget {
  const _Chip({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(AppRadii.pill),
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
        decoration: BoxDecoration(
          color: selected
              ? AppColors.primary.withValues(alpha: 0.12)
              : context.sg.surface,
          borderRadius: BorderRadius.circular(AppRadii.pill),
          border: Border.all(
            color: selected ? AppColors.primary : context.sg.border,
          ),
        ),
        child: Text(
          label,
          style: TextStyle(
            fontSize: 13,
            fontWeight: FontWeight.w600,
            color: selected ? AppColors.primary : context.sg.textPrimary,
          ),
        ),
      ),
    );
  }
}
