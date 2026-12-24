import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../data/cargo_clearance_repository.dart';
import '../models/cargo_clearance_models.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/constants/app_theme.dart';

class CargoClearanceDashboardScreen extends ConsumerStatefulWidget {
  const CargoClearanceDashboardScreen({super.key});

  @override
  ConsumerState<CargoClearanceDashboardScreen> createState() =>
      _CargoClearanceDashboardScreenState();
}

class _CargoClearanceDashboardScreenState
    extends ConsumerState<CargoClearanceDashboardScreen> {
  CargoDashboardSummary? _summary;
  List<CargoShipmentItem> _shipments = [];
  bool _loading = true;
  bool _isOperationsView = true;

  @override
  void initState() {
    super.initState();
    ref.read(cargoOfflineSyncServiceProvider);
    _loadData();
  }

  Future<void> _loadData() async {
    setState(() => _loading = true);
    final repo = ref.read(cargoClearanceRepositoryProvider);
    try {
      final results = await Future.wait([
        repo.getDashboardSummary(),
        repo.getShipments(),
      ]);
      if (!mounted) return;
      setState(() {
        _summary = results[0] as CargoDashboardSummary;
        _shipments = results[1] as List<CargoShipmentItem>;
        _loading = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() => _loading = false);
    }
  }

  Future<void> _syncOffline() async {
    final repo = ref.read(cargoClearanceRepositoryProvider);
    try {
      final synced = await repo.syncPendingActions(retryFailed: true);
      if (!mounted) return;
      ref.read(cargoOfflineSyncErrorProvider.notifier).state = null;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.l10n.cargoSynced(synced))),
      );
      await _loadData();
    } catch (error) {
      if (!mounted) return;
      ref.read(cargoOfflineSyncErrorProvider.notifier).state = error.toString();
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(context.l10n.cargoSyncFailed('$error')),
        ),
      );
    }
  }

  Future<void> _showOfflineIssues() async {
    try {
      final actions = await ref.read(cargoOfflineQueueProvider).getAll();
      final issues =
          actions.where((action) => action.status != 'pending').toList();
      if (!mounted) return;
      await showDialog<void>(
        context: context,
        builder: (context) => AlertDialog(
          title: Text(context.l10n.cargoIssuesTitle),
          content: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 420),
            child: ListView(
              shrinkWrap: true,
              children: [
                for (final action in issues)
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    title: Text('${action.actionType} · ${action.status}'),
                    subtitle:
                        Text(action.lastError ?? 'No error details available.'),
                  ),
              ],
            ),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(context),
              child: Text(context.l10n.close),
            ),
          ],
        ),
      );
    } catch (error) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(context.l10n.cargoReadQueueFailed('$error')),
        ),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final queueSummary = ref.watch(cargoOfflineQueueSummaryProvider);
    final queueError = ref.watch(cargoOfflineSyncErrorProvider);
    final pendingOffline = queueSummary.asData?.value.pending ?? 0;
    final needsAttention = queueSummary.asData?.value.needsAttention ?? 0;
    return Scaffold(
      appBar: AppBar(
        title: Text(context.l10n.cargoAppTitle),
        actions: [
          TextButton(
            onPressed: () =>
                setState(() => _isOperationsView = !_isOperationsView),
            child: Text(_isOperationsView ? 'Staff View' : 'Importer View'),
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: _loadData,
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            if (pendingOffline > 0)
              Card(
                color: context.sg.on(Colors.amber.shade50,
                    context.sg.warning.withValues(alpha: 0.14)),
                child: ListTile(
                  leading: const Icon(Icons.cloud_off, color: Colors.orange),
                  title: Text(context.l10n.cargoPendingOffline(pendingOffline)),
                  subtitle: Text(context.l10n.cargoQueuedTapToSync),
                  trailing: TextButton(
                    onPressed: _syncOffline,
                    child: Text(context.l10n.syncNow),
                  ),
                ),
              ),
            if (needsAttention > 0)
              Card(
                color: context.sg.on(Colors.red.shade50,
                    context.sg.danger.withValues(alpha: 0.14)),
                child: ListTile(
                  leading: const Icon(Icons.sync_problem, color: Colors.red),
                  title: Text(context.l10n.cargoNeedsAttention(needsAttention)),
                  trailing: TextButton(
                    onPressed: _showOfflineIssues,
                    child: Text(context.l10n.flView),
                  ),
                ),
              ),
            if (queueSummary.hasError || queueError != null)
              Card(
                color: context.sg.on(Colors.red.shade50,
                    context.sg.danger.withValues(alpha: 0.14)),
                child: ListTile(
                  leading: const Icon(Icons.error_outline, color: Colors.red),
                  title: Text(context.l10n.cargoQueueFailed),
                  subtitle: Text(
                    queueError ?? queueSummary.error.toString(),
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
              ),
            if (_loading)
              const Padding(
                padding: EdgeInsets.symmetric(vertical: 32),
                child: Center(child: CircularProgressIndicator()),
              )
            else if (_summary != null) ...[
              Wrap(
                spacing: 12,
                runSpacing: 12,
                children: [
                  _KpiCard(
                    label: 'Total (${_summary!.windowLabel})',
                    value: '${_summary!.totalShipments}',
                  ),
                  _KpiCard(
                    label: 'Pending Clearance',
                    value: '${_summary!.pendingClearance}',
                  ),
                  _KpiCard(
                    label: 'Released',
                    value: '${_summary!.releasedCargo}',
                  ),
                  _KpiCard(
                    label: 'Open Tasks',
                    value: '${_summary!.openFollowUpTasks}',
                  ),
                ],
              ),
              const SizedBox(height: 16),
            ],
            Text(
              _isOperationsView ? 'Assigned Shipments' : 'My Shipments',
              style: Theme.of(context).textTheme.titleMedium,
            ),
            const SizedBox(height: 8),
            for (final s in _shipments)
              Card(
                child: ListTile(
                  title: Text('${s.shipmentNo} · ${s.transportMode}'),
                  subtitle: Text(
                    '${s.importerName}\n${s.originCity ?? 'Origin'} → ${s.destinationCity} · ${s.referenceNumber}',
                  ),
                  isThreeLine: true,
                  trailing: Chip(label: Text(s.status)),
                  onTap: () =>
                      context.push('/cargo-clearance/shipments/${s.id}'),
                ),
              ),
            if (!_loading && _shipments.isEmpty)
              Padding(
                padding: const EdgeInsets.all(24),
                child: Center(child: Text(context.l10n.cargoNoShipments)),
              ),
          ],
        ),
      ),
    );
  }
}

class _KpiCard extends StatelessWidget {
  const _KpiCard({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: 155,
      child: Card(
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(label, style: Theme.of(context).textTheme.bodySmall),
              const SizedBox(height: 4),
              Text(value, style: Theme.of(context).textTheme.headlineSmall),
            ],
          ),
        ),
      ),
    );
  }
}
