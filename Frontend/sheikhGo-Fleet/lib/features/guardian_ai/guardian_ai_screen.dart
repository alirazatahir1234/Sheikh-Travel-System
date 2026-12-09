import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api/dio_client.dart';

class GuardianAiScreen extends ConsumerStatefulWidget {
  const GuardianAiScreen({super.key});

  @override
  ConsumerState<GuardianAiScreen> createState() => _GuardianAiScreenState();
}

class _GuardianAiScreenState extends ConsumerState<GuardianAiScreen> {
  bool _loading = true;
  String? _error;
  Map<String, dynamic>? _overview;
  List<dynamic> _alerts = const [];

  @override
  void initState() {
    super.initState();
    _loadData();
  }

  Future<void> _loadData() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final dio = ref.read(dioProvider);
      final ovRes = await dio.get('/guardian-ai/overview');
      final alRes = await dio.get(
        '/guardian-ai/alerts',
        queryParameters: {'status': 'Active'},
      );
      if (!mounted) return;
      final ovRaw = ovRes.data;
      final alRaw = alRes.data;
      setState(() {
        _overview = (ovRaw is Map && ovRaw['data'] is Map)
            ? Map<String, dynamic>.from(ovRaw['data'] as Map)
            : (ovRaw is Map ? Map<String, dynamic>.from(ovRaw) : null);
        _alerts = (alRaw is Map && alRaw['data'] is List)
            ? List<dynamic>.from(alRaw['data'] as List)
            : (alRaw is List ? List<dynamic>.from(alRaw) : const []);
        _loading = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _error = 'Unable to load Guardian AI security status.';
        _loading = false;
      });
    }
  }

  Future<void> _reportVehicleStolen(int vehicleId, String plateNumber) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Report Vehicle Stolen'),
        content: Text(
          'Open an emergency theft incident for $plateNumber? '
          'Our Security Operations Center and your emergency contacts will be notified. '
          'Please contact law enforcement rather than pursuing suspected thieves personally.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: const Text('Cancel'),
          ),
          ElevatedButton(
            style: ElevatedButton.styleFrom(
              backgroundColor: Colors.red.shade700,
              foregroundColor: Colors.white,
            ),
            onPressed: () => Navigator.pop(ctx, true),
            child: const Text('REPORT STOLEN'),
          ),
        ],
      ),
    );

    if (confirmed != true) return;

    try {
      final dio = ref.read(dioProvider);
      await dio.post(
        '/guardian-ai/incidents/report-stolen',
        data: {'vehicleId': vehicleId},
      );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text('Emergency theft incident opened for $plateNumber.'),
        ),
      );
      await _loadData();
    } catch (_) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Failed to submit theft report.')),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final vehicles = (_overview?['vehicles'] as List<dynamic>?) ?? const [];

    return Scaffold(
      appBar: AppBar(
        title: const Text('SheikhGo Guardian AI'),
        actions: [
          IconButton(onPressed: _loadData, icon: const Icon(Icons.refresh)),
        ],
      ),
      body: _loading
          ? const Center(child: CircularProgressIndicator())
          : _error != null
              ? Center(
                  child: Text(
                    _error!,
                    style: const TextStyle(color: Colors.red),
                  ),
                )
              : RefreshIndicator(
                  onRefresh: _loadData,
                  child: ListView(
                    padding: const EdgeInsets.all(16),
                    children: [
                      if (_alerts.isNotEmpty) ...[
                        Text(
                          'Active Security Alerts (${_alerts.length})',
                          style: Theme.of(context)
                              .textTheme
                              .titleMedium
                              ?.copyWith(fontWeight: FontWeight.bold),
                        ),
                        const SizedBox(height: 8),
                        ..._alerts.take(5).map((a) {
                          final map = Map<String, dynamic>.from(a as Map);
                          return Card(
                            color: Colors.red.shade50,
                            child: ListTile(
                              leading: const Icon(
                                Icons.warning_amber_rounded,
                                color: Colors.red,
                              ),
                              title: Text('${map['title'] ?? 'Security Alert'}'),
                              subtitle: Text(
                                '${map['plateNumber'] ?? ''} · Risk ${map['riskScore']}/100',
                              ),
                            ),
                          );
                        }),
                        const SizedBox(height: 16),
                      ],
                      Text(
                        'Protected Vehicles (${vehicles.length})',
                        style: Theme.of(context)
                            .textTheme
                            .titleMedium
                            ?.copyWith(fontWeight: FontWeight.bold),
                      ),
                      const SizedBox(height: 8),
                      ...vehicles.map((v) {
                        final map = Map<String, dynamic>.from(v as Map);
                        final isOnline = map['isOnline'] == true;
                        final status =
                            (map['securityStatus'] ?? 'Protected').toString();
                        final plate = (map['plateNumber'] ?? '').toString();
                        final vehicleId = (map['vehicleId'] as num).toInt();
                        final isCritical = status == 'Critical';
                        final isWarning = status == 'Warning';
                        final chipLabel =
                            !isOnline ? 'Offline — unmonitored' : status;
                        final chipColor = !isOnline
                            ? Colors.grey.shade200
                            : isCritical
                                ? Colors.red.shade100
                                : isWarning
                                    ? Colors.amber.shade100
                                    : Colors.green.shade100;

                        return Card(
                          margin: const EdgeInsets.only(bottom: 12),
                          child: Padding(
                            padding: const EdgeInsets.all(14),
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Row(
                                  mainAxisAlignment:
                                      MainAxisAlignment.spaceBetween,
                                  children: [
                                    Expanded(
                                      child: Text(
                                        '${map['vehicleName'] ?? 'Vehicle'} ($plate)',
                                        style: const TextStyle(
                                          fontWeight: FontWeight.bold,
                                          fontSize: 15,
                                        ),
                                      ),
                                    ),
                                    Chip(
                                      label: Text(chipLabel),
                                      backgroundColor: chipColor,
                                    ),
                                  ],
                                ),
                                const SizedBox(height: 6),
                                Text(
                                  'Risk Score: ${map['lastRiskScore'] ?? 0}/100 · '
                                  '${map['isOnline'] == true ? 'Online' : 'Offline'} · '
                                  '${_protectionLabel(map)}',
                                  style: TextStyle(
                                    color: Colors.grey.shade700,
                                    fontSize: 13,
                                  ),
                                ),
                                const SizedBox(height: 10),
                                SizedBox(
                                  width: double.infinity,
                                  child: ElevatedButton.icon(
                                    style: ElevatedButton.styleFrom(
                                      backgroundColor: Colors.red.shade700,
                                      foregroundColor: Colors.white,
                                    ),
                                    onPressed: () =>
                                        _reportVehicleStolen(vehicleId, plate),
                                    icon: const Icon(Icons.shield_outlined),
                                    label: const Text('REPORT VEHICLE STOLEN'),
                                  ),
                                ),
                              ],
                            ),
                          ),
                        );
                      }),
                    ],
                  ),
                ),
    );
  }

  /// Derives a human label from the three automatic-arming fields on a vehicle
  /// overview row. Falls back to the legacy Armed / Disarmed strings when the
  /// backend has not shipped the automatic-arming columns yet.
  String _protectionLabel(Map<String, dynamic> map) {
    final mode = (map['armingMode'] as String?) ?? '';
    final isArmed = map['isArmed'] == true;
    final autoArmAt = map['autoArmAt'] as String?;

    if (mode == 'Automatic') {
      if (isArmed) return 'Protected';
      if (autoArmAt != null && autoArmAt.isNotEmpty) {
        final at = DateTime.tryParse(autoArmAt);
        if (at != null) {
          final mins = at.toUtc().difference(DateTime.now().toUtc()).inMinutes;
          if (mins > 0) return 'Auto-arming in ${mins}m';
        }
      }
      return 'Driving';
    }
    return isArmed ? 'Armed' : 'Disarmed';
  }
}
