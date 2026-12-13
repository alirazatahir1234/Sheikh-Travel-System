import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../data/cargo_clearance_repository.dart';
import '../models/cargo_clearance_models.dart';
import '../../../core/l10n/l10n.dart';

class CargoShipmentDetailScreen extends ConsumerStatefulWidget {
  const CargoShipmentDetailScreen({super.key, required this.shipmentId});

  final int shipmentId;

  @override
  ConsumerState<CargoShipmentDetailScreen> createState() =>
      _CargoShipmentDetailScreenState();
}

class _CargoShipmentDetailScreenState
    extends ConsumerState<CargoShipmentDetailScreen> {
  CargoShipmentDetail? _detail;
  bool _loading = true;
  String _selectedStatus = 'InTransit';
  final _locationCtrl = TextEditingController();
  final _remarksCtrl = TextEditingController();

  static const _statuses = [
    'BookingConfirmed',
    'DocumentsVerified',
    'InTransit',
    'Arrived',
    'UnderAssessment',
    'DutyPending',
    'Examination',
    'CustomsApproved',
    'CargoReleased',
    'OutForDelivery',
    'Delivered',
    'OnHold',
  ];

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _locationCtrl.dispose();
    _remarksCtrl.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    setState(() => _loading = true);
    try {
      final d = await ref
          .read(cargoClearanceRepositoryProvider)
          .getShipmentById(widget.shipmentId);
      if (!mounted) return;
      setState(() {
        _detail = d;
        _loading = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() => _loading = false);
    }
  }

  Future<void> _submitStatusUpdate() async {
    final synced =
        await ref.read(cargoClearanceRepositoryProvider).addTrackingUpdate(
              shipmentId: widget.shipmentId,
              newStatus: _selectedStatus,
              location: _locationCtrl.text.trim().isEmpty
                  ? null
                  : _locationCtrl.text.trim(),
              remarks: _remarksCtrl.text.trim().isEmpty
                  ? null
                  : _remarksCtrl.text.trim(),
            );
    if (!mounted) return;
    _remarksCtrl.clear();
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(
          synced ? 'Status updated online' : 'Offline: queued in Hive for sync',
        ),
      ),
    );
    await _load();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: Text(
            _detail?.summary.shipmentNo ?? 'Shipment #${widget.shipmentId}'),
      ),
      body: _loading
          ? const Center(child: CircularProgressIndicator())
          : _detail == null
              ? Center(child: Text(context.l10n.cargoDetailLoadFailed))
              : ListView(
                  padding: const EdgeInsets.all(16),
                  children: [
                    Card(
                      child: ListTile(
                        title: Text(_detail!.summary.importerName),
                        subtitle: Text(
                          context.l10n.cargoRouteSummary(
                            _detail!.summary.transportMode,
                            _detail!.summary.originCity ??
                                context.l10n.cargoOrigin,
                            _detail!.summary.destinationCity,
                            _detail!.summary.referenceNumber,
                          ),
                        ),
                        trailing: Chip(label: Text(_detail!.summary.status)),
                      ),
                    ),
                    const SizedBox(height: 12),
                    Card(
                      child: Padding(
                        padding: const EdgeInsets.all(12),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.stretch,
                          children: [
                            Text(
                              context.l10n.cargoUpdateStatusTitle,
                              style: Theme.of(context).textTheme.titleSmall,
                            ),
                            const SizedBox(height: 8),
                            DropdownButtonFormField<String>(
                              value: _selectedStatus,
                              items: _statuses
                                  .map(
                                    (s) => DropdownMenuItem(
                                      value: s,
                                      child: Text(s),
                                    ),
                                  )
                                  .toList(),
                              onChanged: (v) {
                                if (v != null)
                                  setState(() => _selectedStatus = v);
                              },
                              decoration: const InputDecoration(
                                labelText: 'New Status',
                                border: OutlineInputBorder(),
                              ),
                            ),
                            const SizedBox(height: 8),
                            TextField(
                              controller: _locationCtrl,
                              decoration: const InputDecoration(
                                labelText: 'Location (Port / Airport)',
                                border: OutlineInputBorder(),
                              ),
                            ),
                            const SizedBox(height: 8),
                            TextField(
                              controller: _remarksCtrl,
                              decoration: const InputDecoration(
                                labelText: 'Remarks',
                                border: OutlineInputBorder(),
                              ),
                            ),
                            const SizedBox(height: 10),
                            ElevatedButton(
                              onPressed: _submitStatusUpdate,
                              child: Text(context.l10n.cargoSubmitUpdate),
                            ),
                          ],
                        ),
                      ),
                    ),
                    const SizedBox(height: 16),
                    Text(
                      context.l10n.cargoTrackingTimeline,
                      style: Theme.of(context).textTheme.titleMedium,
                    ),
                    const SizedBox(height: 8),
                    for (final ev in _detail!.trackingHistory)
                      ListTile(
                        leading: const Icon(Icons.local_shipping_outlined),
                        title: Text('${ev.newStatus} (${ev.source})'),
                        subtitle: Text(
                          '${ev.location ?? '—'} · ${ev.remarks ?? ''}',
                        ),
                      ),
                  ],
                ),
    );
  }
}
