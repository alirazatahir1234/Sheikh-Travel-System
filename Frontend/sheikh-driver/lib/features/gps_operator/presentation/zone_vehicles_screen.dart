import 'package:flutter/material.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';
import '../../fleet/domain/fleet_models.dart';
import 'zone_editor_parts.dart';

/// Which vehicles a zone watches; pops with the chosen ids.
class ZoneVehiclesScreen extends StatefulWidget {
  const ZoneVehiclesScreen({
    super.key,
    required this.vehicles,
    required this.selected,
  });

  final List<FleetVehicleLocation> vehicles;

  /// May hold vehicles that are not in [vehicles]; those stay chosen.
  final Set<int> selected;

  @override
  State<ZoneVehiclesScreen> createState() => _ZoneVehiclesScreenState();
}

class _ZoneVehiclesScreenState extends State<ZoneVehiclesScreen> {
  late final Set<int> _selected = {...widget.selected};
  late final Set<int> _allIds = {for (final v in widget.vehicles) v.vehicleId};
  String _query = '';

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final q = _query.trim().toLowerCase();
    final rows = widget.vehicles
        .where((v) =>
            q.isEmpty ||
            v.vehicleName.toLowerCase().contains(q) ||
            v.registrationNumber.toLowerCase().contains(q))
        .toList();
    final all = _allIds.isNotEmpty && _selected.containsAll(_allIds);

    return Scaffold(
      backgroundColor: p.card,
      appBar: AppBar(title: Text(context.l10n.zoneWhichVehicles)),
      body: SafeArea(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 8, 20, 0),
              child: TextField(
                decoration: InputDecoration(
                  hintText: context.l10n.searchVehicles,
                  prefixIcon: const Icon(Icons.search_rounded),
                ),
                onChanged: (v) => setState(() => _query = v),
              ),
            ),
            if (q.isEmpty && _allIds.isNotEmpty)
              Padding(
                padding: const EdgeInsets.fromLTRB(20, 14, 20, 0),
                child: Semantics(
                  button: true,
                  selected: all,
                  child: Material(
                    color: p.chipBg,
                    borderRadius: BorderRadius.circular(18),
                    child: InkWell(
                      borderRadius: BorderRadius.circular(18),
                      onTap: () => setState(() => all
                          ? _selected.removeAll(_allIds)
                          : _selected.addAll(_allIds)),
                      child: ConstrainedBox(
                        constraints: const BoxConstraints(minHeight: 60),
                        child: Padding(
                          padding: const EdgeInsets.symmetric(horizontal: 14),
                          child: Row(
                            children: [
                              Expanded(
                                child: Text(
                                  context.l10n.zoneAllVehicles(_allIds.length),
                                  style: TextStyle(
                                    fontSize: 17,
                                    fontWeight: FontWeight.w700,
                                    color: p.textPrimary,
                                  ),
                                ),
                              ),
                              ZoneTick(on: all),
                            ],
                          ),
                        ),
                      ),
                    ),
                  ),
                ),
              ),
            Expanded(
              child: rows.isEmpty
                  ? Center(
                      child: Text(
                        context.l10n.noVehiclesFound,
                        style: TextStyle(color: p.textMuted),
                      ),
                    )
                  : ListView.separated(
                      padding: const EdgeInsets.fromLTRB(20, 6, 20, 6),
                      itemCount: rows.length,
                      separatorBuilder: (_, __) =>
                          Divider(height: 1, color: p.divider),
                      itemBuilder: (_, i) {
                        final v = rows[i];
                        final on = _selected.contains(v.vehicleId);
                        return Semantics(
                          selected: on,
                          child: ListTile(
                            contentPadding:
                                const EdgeInsets.symmetric(horizontal: 14),
                            title: Text(
                              v.registrationNumber,
                              style: TextStyle(
                                fontSize: 16,
                                fontWeight: FontWeight.w700,
                                color: p.textPrimary,
                              ),
                            ),
                            subtitle: Text(
                              [v.vehicleName, v.companyName]
                                  .whereType<String>()
                                  .join(' · '),
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: TextStyle(color: p.textSecondary),
                            ),
                            trailing: ZoneTick(on: on),
                            onTap: () => setState(() => on
                                ? _selected.remove(v.vehicleId)
                                : _selected.add(v.vehicleId)),
                          ),
                        );
                      },
                    ),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 10, 20, 16),
              child: ZoneMainButton(
                label: context.l10n.zoneUseVehicles(_selected.length),
                onPressed: () => Navigator.of(context).pop(_selected),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
