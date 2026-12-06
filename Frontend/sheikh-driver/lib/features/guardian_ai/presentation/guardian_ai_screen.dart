import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/dio_client.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';

/// SheikhGo Guardian AI — vehicle security status, active alerts and theft reporting.
///
/// The owner is alerted first. "This was me" acknowledges an alert, which stops the
/// automatic escalation to emergency contacts and the security centre (after 5 minutes).
class GuardianAiScreen extends ConsumerStatefulWidget {
  const GuardianAiScreen({super.key});

  @override
  ConsumerState<GuardianAiScreen> createState() => _GuardianAiScreenState();
}

class _GuardianAiScreenState extends ConsumerState<GuardianAiScreen> {
  bool _loading = true;
  String? _error;
  Map<String, dynamic>? _overview;
  List<Map<String, dynamic>> _alerts = const [];
  final Set<int> _busyAlertIds = {};

  @override
  void initState() {
    super.initState();
    _loadData();
  }

  /// API returns either the DTO itself or the `{ success, data }` envelope.
  static dynamic _unwrap(dynamic body) =>
      (body is Map && (body.containsKey('data') || body.containsKey('Data')))
          ? (body['data'] ?? body['Data'])
          : body;

  static List<Map<String, dynamic>> _asList(dynamic value) => value is List
      ? value
          .whereType<Map<dynamic, dynamic>>()
          .map((e) => Map<String, dynamic>.from(e))
          .toList()
      : const [];

  Future<void> _loadData() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final dio = ref.read(dioProvider);
      final results = await Future.wait([
        dio.get('/guardian-ai/overview'),
        dio.get('/guardian-ai/alerts', queryParameters: {'status': 'Active'}),
      ]);
      if (!mounted) return;
      final overview = _unwrap(results[0].data);
      setState(() {
        _overview =
            overview is Map ? Map<String, dynamic>.from(overview) : null;
        _alerts = _asList(_unwrap(results[1].data));
        _loading = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _error = 'Could not load Guardian AI security status. Pull to retry.';
        _loading = false;
      });
    }
  }

  Future<void> _confirmItWasMe(Map<String, dynamic> alert) async {
    final id = (alert['id'] as num?)?.toInt();
    if (id == null || _busyAlertIds.contains(id)) return;
    setState(() => _busyAlertIds.add(id));
    try {
      await ref.read(dioProvider).post('/guardian-ai/alerts/$id/acknowledge');
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Marked as authorized. No further escalation.'),
        ),
      );
      await _loadData();
    } catch (_) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Could not confirm. Please try again.')),
      );
    } finally {
      if (mounted) setState(() => _busyAlertIds.remove(id));
    }
  }

  Future<void> _reportVehicleStolen(int vehicleId, String plateNumber) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Report vehicle stolen?'),
        content: Text(
          'This opens an emergency theft incident for $plateNumber. '
          'The security centre and your emergency contacts will be notified.\n\n'
          'Contact the police. Do not try to follow or stop the thieves yourself.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            style: FilledButton.styleFrom(
              backgroundColor: AppColors.error,
              foregroundColor: Colors.white,
            ),
            onPressed: () => Navigator.pop(ctx, true),
            child: const Text('Report stolen'),
          ),
        ],
      ),
    );
    if (confirmed != true) return;

    try {
      await ref.read(dioProvider).post(
        '/guardian-ai/incidents/report-stolen',
        data: {'vehicleId': vehicleId},
      );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text('Theft incident opened for $plateNumber.')),
      );
      await _loadData();
    } catch (_) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Could not submit the theft report.')),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final session = ref.watch(fleetSessionProvider);
    final canAcknowledge =
        session?.hasPermission(FleetPermissions.guardianAcknowledge) ?? false;
    final canReportTheft =
        session?.hasPermission(FleetPermissions.guardianIncidentManage) ??
            false;
    final vehicles = _asList(_overview?['vehicles']);

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: const Text('Guardian AI'),
        actions: [
          IconButton(
            tooltip: 'Refresh',
            onPressed: _loading ? null : _loadData,
            icon: const Icon(Icons.refresh),
          ),
        ],
      ),
      body: _loading
          ? const Center(child: SgBrandLoader())
          : RefreshIndicator(
              onRefresh: _loadData,
              child: ListView(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                children: [
                  if (_error != null)
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 24),
                      child: Text(
                        _error!,
                        textAlign: TextAlign.center,
                        style: const TextStyle(color: AppColors.error),
                      ),
                    )
                  else ...[
                    _SummaryRow(overview: _overview, activeAlerts: _alerts.length),
                    const SizedBox(height: 20),
                    _SectionTitle('Active alerts (${_alerts.length})'),
                    const SizedBox(height: 8),
                    if (_alerts.isEmpty)
                      Text(
                        'No active security alerts.',
                        style: TextStyle(color: context.sg.textSecondary),
                      )
                    else
                      ..._alerts.map(
                        (a) => _AlertCard(
                          alert: a,
                          busy: _busyAlertIds
                              .contains((a['id'] as num?)?.toInt()),
                          onItWasMe:
                              canAcknowledge ? () => _confirmItWasMe(a) : null,
                        ),
                      ),
                    const SizedBox(height: 20),
                    _SectionTitle('Vehicles (${vehicles.length})'),
                    const SizedBox(height: 8),
                    ...vehicles.map(
                      (v) => _VehicleCard(
                        vehicle: v,
                        onReportStolen: canReportTheft
                            ? () => _reportVehicleStolen(
                                  (v['vehicleId'] as num).toInt(),
                                  (v['plateNumber'] ?? '').toString(),
                                )
                            : null,
                      ),
                    ),
                  ],
                ],
              ),
            ),
    );
  }
}

class _SectionTitle extends StatelessWidget {
  const _SectionTitle(this.text);
  final String text;

  @override
  Widget build(BuildContext context) => Text(
        text,
        style: Theme.of(context).textTheme.titleMedium?.copyWith(
              fontWeight: FontWeight.w700,
              color: context.sg.textPrimary,
            ),
      );
}

class _SummaryRow extends StatelessWidget {
  const _SummaryRow({required this.overview, required this.activeAlerts});
  final Map<String, dynamic>? overview;
  final int activeAlerts;

  @override
  Widget build(BuildContext context) {
    String n(String key) => '${(overview?[key] as num?)?.toInt() ?? 0}';
    final tiles = [
      ('Armed', n('armedVehicles'), AppColors.primary),
      ('Alerts', '$activeAlerts', activeAlerts > 0 ? AppColors.error : AppColors.success),
      ('Offline', n('offlineDevices'), AppColors.warning),
    ];
    return Row(
      children: [
        for (final (label, value, color) in tiles)
          Expanded(
            child: Container(
              margin: const EdgeInsets.symmetric(horizontal: 4),
              padding: const EdgeInsets.symmetric(vertical: 12),
              decoration: BoxDecoration(
                color: context.sg.card,
                borderRadius: BorderRadius.circular(AppRadii.lg),
                border: Border.all(color: context.sg.border),
              ),
              child: Column(
                children: [
                  Text(
                    value,
                    style: TextStyle(
                      fontSize: 22,
                      fontWeight: FontWeight.w800,
                      color: color,
                    ),
                  ),
                  const SizedBox(height: 2),
                  Text(label, style: TextStyle(color: context.sg.textSecondary)),
                ],
              ),
            ),
          ),
      ],
    );
  }
}

class _AlertCard extends StatelessWidget {
  const _AlertCard({required this.alert, required this.busy, this.onItWasMe});
  final Map<String, dynamic> alert;
  final bool busy;
  final VoidCallback? onItWasMe;

  @override
  Widget build(BuildContext context) {
    final level = (alert['riskLevel'] ?? '').toString();
    final color = level == 'Critical'
        ? AppColors.error
        : level == 'High'
            ? AppColors.warning
            : AppColors.info;
    return Card(
      margin: const EdgeInsets.only(bottom: 10),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Icon(Icons.warning_amber_rounded, color: color),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    '${alert['title'] ?? 'Security alert'}',
                    style: const TextStyle(fontWeight: FontWeight.w700),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 4),
            Text(
              '${alert['plateNumber'] ?? ''} · Risk ${alert['riskScore'] ?? 0}/100',
              style: TextStyle(color: context.sg.textSecondary),
            ),
            if (onItWasMe != null) ...[
              const SizedBox(height: 8),
              Align(
                alignment: Alignment.centerRight,
                child: OutlinedButton.icon(
                  onPressed: busy ? null : onItWasMe,
                  icon: const Icon(Icons.verified_user_outlined),
                  label: const Text('This was me'),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _VehicleCard extends StatelessWidget {
  const _VehicleCard({required this.vehicle, this.onReportStolen});
  final Map<String, dynamic> vehicle;
  final VoidCallback? onReportStolen;

  @override
  Widget build(BuildContext context) {
    final isOnline = vehicle['isOnline'] == true;
    final isArmed = vehicle['isArmed'] == true;
    final status = (vehicle['securityStatus'] ?? 'Protected').toString();

    // Never show "Protected" for a tracker that is not reporting (spec §8).
    final (label, color) = !isOnline
        ? ('Offline — not monitored', context.sg.textMuted)
        : status == 'Critical'
            ? ('Critical', AppColors.error)
            : status == 'Warning'
                ? ('Warning', AppColors.warning)
                : ('Protected', AppColors.success);

    return Card(
      margin: const EdgeInsets.only(bottom: 12),
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    '${vehicle['vehicleName'] ?? 'Vehicle'} '
                    '(${vehicle['plateNumber'] ?? ''})',
                    style: const TextStyle(
                      fontWeight: FontWeight.w700,
                      fontSize: 15,
                    ),
                  ),
                ),
                Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                  decoration: BoxDecoration(
                    color: color.withValues(alpha: 0.12),
                    borderRadius: BorderRadius.circular(20),
                  ),
                  child: Text(
                    label,
                    style: TextStyle(color: color, fontWeight: FontWeight.w600),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 6),
            Text(
              '${isArmed ? 'Armed' : 'Not armed'} · '
              'Risk ${vehicle['lastRiskScore'] ?? 0}/100',
              style: TextStyle(color: context.sg.textSecondary, fontSize: 13),
            ),
            if (onReportStolen != null) ...[
              const SizedBox(height: 10),
              SizedBox(
                width: double.infinity,
                child: FilledButton.icon(
                  style: FilledButton.styleFrom(
                    backgroundColor: AppColors.error,
                    foregroundColor: Colors.white,
                  ),
                  onPressed: onReportStolen,
                  icon: const Icon(Icons.report_outlined),
                  label: const Text('REPORT VEHICLE STOLEN'),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}
