import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../data/guardian_offline_theft_queue.dart';
import '../../../core/l10n/l10n.dart';

/// SheikhGo Guardian AI — vehicle security status, arm/disarm, schedules,
/// emergency contacts, notification preferences/voice consent, active alerts,
/// deep-link alert focus, and offline-resilient theft reporting.
class GuardianAiScreen extends ConsumerStatefulWidget {
  const GuardianAiScreen({
    super.key,
    this.initialAlertId,
    this.initialVehicleId,
  });

  final int? initialAlertId;
  final int? initialVehicleId;

  @override
  ConsumerState<GuardianAiScreen> createState() => _GuardianAiScreenState();
}

class _GuardianAiScreenState extends ConsumerState<GuardianAiScreen> {
  bool _loading = true;
  String? _error;
  Map<String, dynamic>? _overview;
  List<Map<String, dynamic>> _alerts = const [];
  List<PendingTheftReport> _offlineQueue = const [];
  final Set<int> _busyAlertIds = {};
  final Set<int> _busyVehicleIds = {};

  @override
  void initState() {
    super.initState();
    _initAndLoad();
  }

  Future<void> _initAndLoad() async {
    await _loadOfflineQueue();
    await _flushOfflineQueue();
    await _loadData();
  }

  static dynamic _unwrap(dynamic body) => ApiResponseParser.dataOrBody(body);

  static List<Map<String, dynamic>> _asList(dynamic value) => value is List
      ? value
          .whereType<Map<dynamic, dynamic>>()
          .map((e) => Map<String, dynamic>.from(e))
          .toList()
      : const [];

  Future<void> _loadOfflineQueue() async {
    try {
      final prefs = await SharedPreferences.getInstance();
      final items = GuardianOfflineTheftQueue.decode(
        prefs.getString(GuardianOfflineTheftQueue.storageKey),
      );
      if (mounted) setState(() => _offlineQueue = items);
    } catch (_) {}
  }

  Future<void> _saveOfflineQueue(List<PendingTheftReport> items) async {
    if (mounted) setState(() => _offlineQueue = items);
    try {
      final prefs = await SharedPreferences.getInstance();
      await prefs.setString(
        GuardianOfflineTheftQueue.storageKey,
        GuardianOfflineTheftQueue.encode(items),
      );
    } catch (_) {}
  }

  Future<void> _flushOfflineQueue() async {
    if (_offlineQueue.isEmpty) return;
    final dio = ref.read(dioProvider);
    var remaining = List<PendingTheftReport>.from(_offlineQueue);
    var sentAny = false;
    for (final item in List<PendingTheftReport>.from(_offlineQueue)) {
      try {
        await dio.post(
          '/guardian-ai/incidents/report-stolen',
          data: {
            'vehicleId': item.vehicleId,
            if (item.notes != null) 'notes': item.notes,
          },
        );
        remaining =
            GuardianOfflineTheftQueue.removeVehicle(remaining, item.vehicleId);
        sentAny = true;
      } catch (_) {
        break;
      }
    }
    if (sentAny) {
      await _saveOfflineQueue(remaining);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(context.l10n.gaQueuedSubmitted),
          ),
        );
      }
    }
  }

  Future<void> _loadData() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    await _flushOfflineQueue();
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
        SnackBar(
          content: Text(context.l10n.gaMarkedAuthorized),
        ),
      );
      await _loadData();
    } catch (_) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.l10n.gaConfirmFailed)),
      );
    } finally {
      if (mounted) setState(() => _busyAlertIds.remove(id));
    }
  }

  Future<void> _toggleArm(Map<String, dynamic> vehicle) async {
    final vehicleId = (vehicle['vehicleId'] as num?)?.toInt();
    if (vehicleId == null || _busyVehicleIds.contains(vehicleId)) return;
    setState(() => _busyVehicleIds.add(vehicleId));
    try {
      final dio = ref.read(dioProvider);
      final profRes = await dio.get('/guardian-ai/vehicles/$vehicleId/profile');
      final p = Map<String, dynamic>.from(_unwrap(profRes.data) as Map);
      final nextArmed = !(p['isArmed'] == true);
      await dio.put(
        '/guardian-ai/vehicles/$vehicleId/profile',
        data: {
          'isArmed': nextArmed,
          'armMode': p['armMode'] ?? 'Manual',
          'authorizedStartHour': p['authorizedStartHour'],
          'authorizedEndHour': p['authorizedEndHour'],
          'alertOnUnauthorizedIgnition':
              p['alertOnUnauthorizedIgnition'] ?? true,
          'alertOnUnauthorizedMovement':
              p['alertOnUnauthorizedMovement'] ?? true,
          'alertOnPowerCut': p['alertOnPowerCut'] ?? true,
          'alertOnGeofenceExit': p['alertOnGeofenceExit'] ?? true,
          'alertOnOffline': p['alertOnOffline'] ?? true,
          'alertOnTamper': p['alertOnTamper'] ?? true,
          'parkingGeofenceEnabled': p['parkingGeofenceEnabled'] ?? true,
          'parkingRadiusMeters': p['parkingRadiusMeters'] ?? 100,
          'armingMode': nextArmed ? 'ManualArmed' : 'ManualDisarmed',
          'autoArmDelayMinutes': p['autoArmDelayMinutes'] ?? 10,
        },
      );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            nextArmed
                ? 'Vehicle armed with automatic parking geofence.'
                : 'Vehicle disarmed.',
          ),
        ),
      );
      await _loadData();
    } catch (_) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.l10n.gaArmingFailed)),
      );
    } finally {
      if (mounted) setState(() => _busyVehicleIds.remove(vehicleId));
    }
  }

  Future<void> _openEmergencyContactsSheet(
    int vehicleId,
    String plateNumber,
  ) async {
    final dio = ref.read(dioProvider);
    List<Map<String, dynamic>> contacts = const [];
    try {
      final res =
          await dio.get('/guardian-ai/vehicles/$vehicleId/emergency-contacts');
      contacts = _asList(_unwrap(res.data));
    } catch (_) {}

    if (!mounted) return;
    final nameCtrl = TextEditingController();
    final phoneCtrl = TextEditingController();
    var receiveVoice = true;

    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setSheetState) => Padding(
          padding: EdgeInsets.fromLTRB(
            16,
            16,
            16,
            MediaQuery.of(ctx).viewInsets.bottom + 16,
          ),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                ctx.l10n.gaEmergencyContactsTitle(plateNumber),
                style: Theme.of(ctx)
                    .textTheme
                    .titleMedium
                    ?.copyWith(fontWeight: FontWeight.w700),
              ),
              const SizedBox(height: 8),
              if (contacts.isEmpty)
                Text(ctx.l10n.gaNoContacts)
              else
                ...contacts.map(
                  (c) => ListTile(
                    dense: true,
                    contentPadding: EdgeInsets.zero,
                    title: Text('${c['name'] ?? ''}'),
                    subtitle: Text(
                      '${c['phoneNumber'] ?? ''} · '
                      '${c['receiveVoiceCall'] == true ? 'SMS/WA/Voice' : 'SMS/WA'}',
                    ),
                    trailing: IconButton(
                      icon: const Icon(Icons.delete_outline),
                      onPressed: () async {
                        final cid = (c['id'] as num?)?.toInt();
                        if (cid == null) return;
                        await dio
                            .delete('/guardian-ai/emergency-contacts/$cid');
                        final refreshed = await dio.get(
                          '/guardian-ai/vehicles/$vehicleId/emergency-contacts',
                        );
                        setSheetState(
                          () => contacts = _asList(_unwrap(refreshed.data)),
                        );
                      },
                    ),
                  ),
                ),
              const Divider(),
              TextField(
                controller: nameCtrl,
                decoration: const InputDecoration(labelText: 'Contact name'),
              ),
              TextField(
                controller: phoneCtrl,
                keyboardType: TextInputType.phone,
                decoration: const InputDecoration(labelText: 'Phone (+92...)'),
              ),
              CheckboxListTile(
                contentPadding: EdgeInsets.zero,
                value: receiveVoice,
                onChanged: (v) => setSheetState(() => receiveVoice = v ?? true),
                title: Text(ctx.l10n.gaIncludeVoiceCall),
              ),
              SizedBox(
                width: double.infinity,
                child: FilledButton(
                  onPressed: () async {
                    if (nameCtrl.text.trim().isEmpty ||
                        phoneCtrl.text.trim().isEmpty) {
                      return;
                    }
                    await dio.post(
                      '/guardian-ai/vehicles/$vehicleId/emergency-contacts',
                      data: {
                        'name': nameCtrl.text.trim(),
                        'phoneNumber': phoneCtrl.text.trim(),
                        'priorityOrder': contacts.length + 1,
                        'receiveSms': true,
                        'receiveWhatsApp': true,
                        'receiveVoiceCall': receiveVoice,
                      },
                    );
                    nameCtrl.clear();
                    phoneCtrl.clear();
                    final refreshed = await dio.get(
                      '/guardian-ai/vehicles/$vehicleId/emergency-contacts',
                    );
                    setSheetState(
                      () => contacts = _asList(_unwrap(refreshed.data)),
                    );
                  },
                  child: Text(ctx.l10n.gaAddContact),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }

  Future<void> _openPreferencesSheet() async {
    final dio = ref.read(dioProvider);
    Map<String, dynamic> pref = {
      'allowPush': true,
      'allowSms': true,
      'allowWhatsApp': true,
      'allowVoiceCall': true,
      'bypassQuietHoursForCritical': true,
      'preferredLanguage': 'en',
      'voiceCallConsentGranted': false,
    };
    try {
      final res = await dio.get('/guardian-ai/preferences');
      final raw = _unwrap(res.data);
      if (raw is Map) pref = Map<String, dynamic>.from(raw);
    } catch (_) {}

    if (!mounted) return;
    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setSheetState) => Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                ctx.l10n.gaPrefsTitle,
                style: Theme.of(ctx)
                    .textTheme
                    .titleMedium
                    ?.copyWith(fontWeight: FontWeight.w700),
              ),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(ctx.l10n.pushNotifications),
                value: pref['allowPush'] == true,
                onChanged: (v) => setSheetState(() => pref['allowPush'] = v),
              ),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(ctx.l10n.gaSmsAlerts),
                value: pref['allowSms'] == true,
                onChanged: (v) => setSheetState(() => pref['allowSms'] = v),
              ),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(ctx.l10n.gaWhatsAppAlerts),
                value: pref['allowWhatsApp'] == true,
                onChanged: (v) =>
                    setSheetState(() => pref['allowWhatsApp'] = v),
              ),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(ctx.l10n.gaVoiceConsent),
                subtitle: Text(ctx.l10n.gaVoiceConsentBody),
                value: pref['voiceCallConsentGranted'] == true,
                onChanged: (v) => setSheetState(() {
                  pref['voiceCallConsentGranted'] = v;
                  pref['allowVoiceCall'] = v;
                }),
              ),
              const SizedBox(height: 8),
              SizedBox(
                width: double.infinity,
                child: FilledButton(
                  onPressed: () async {
                    await dio.put(
                      '/guardian-ai/preferences',
                      data: {
                        'allowPush': pref['allowPush'] == true,
                        'allowSms': pref['allowSms'] == true,
                        'allowWhatsApp': pref['allowWhatsApp'] == true,
                        'allowVoiceCall': pref['allowVoiceCall'] == true,
                        'bypassQuietHoursForCritical':
                            pref['bypassQuietHoursForCritical'] ?? true,
                        'preferredLanguage': pref['preferredLanguage'] ?? 'en',
                        'voiceCallConsentGranted':
                            pref['voiceCallConsentGranted'] == true,
                        'voiceCallConsentSource': 'mobile-app',
                      },
                    );
                    if (ctx.mounted) Navigator.pop(ctx);
                    if (mounted) {
                      ScaffoldMessenger.of(context).showSnackBar(
                        SnackBar(
                          content: Text(context.l10n.gaPrefsSaved),
                        ),
                      );
                    }
                  },
                  child: Text(ctx.l10n.gaSavePrefs),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }

  Future<void> _reportVehicleStolen(int vehicleId, String plateNumber) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(ctx.l10n.gaReportStolenTitle),
        content: Text(ctx.l10n.gaReportStolenBody(plateNumber)),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: Text(ctx.l10n.cancel),
          ),
          FilledButton(
            style: FilledButton.styleFrom(
              backgroundColor: AppColors.error,
              foregroundColor: Colors.white,
            ),
            onPressed: () => Navigator.pop(ctx, true),
            child: Text(ctx.l10n.gaReportStolen),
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
        SnackBar(
          content: Text(context.l10n.gaTheftOpened(plateNumber)),
        ),
      );
      await _loadData();
    } catch (_) {
      final updated = GuardianOfflineTheftQueue.enqueue(
        _offlineQueue,
        PendingTheftReport(
          vehicleId: vehicleId,
          plateNumber: plateNumber,
          queuedAtUtc: DateTime.now().toUtc(),
          notes: 'Queued offline from SheikhGo mobile app.',
        ),
      );
      await _saveOfflineQueue(updated);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(context.l10n.gaTheftQueuedOffline(plateNumber)),
        ),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final session = ref.watch(fleetSessionProvider);
    final canAcknowledge =
        session?.hasPermission(FleetPermissions.guardianAcknowledge) ?? false;
    final canManage =
        session?.hasPermission(FleetPermissions.guardianManage) ?? false;
    final canReportTheft =
        session?.hasPermission(FleetPermissions.guardianIncidentManage) ??
            false;
    final vehicles = _asList(_overview?['vehicles']);

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Text(context.l10n.gaTitle),
        actions: [
          if (canManage)
            IconButton(
              tooltip: 'Alert Preferences & Voice Consent',
              onPressed: _openPreferencesSheet,
              icon: const Icon(Icons.tune_rounded),
            ),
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
                  if (_offlineQueue.isNotEmpty)
                    Card(
                      color: AppColors.warning.withValues(alpha: 0.14),
                      margin: const EdgeInsets.only(bottom: 12),
                      child: ListTile(
                        leading: const Icon(Icons.cloud_off,
                            color: AppColors.warning),
                        title: Text(
                          context.l10n.gaQueuedCount(_offlineQueue.length),
                          style: const TextStyle(fontWeight: FontWeight.w700),
                        ),
                        subtitle: Text(context.l10n.gaPullToRetry),
                      ),
                    ),
                  if (_error != null)
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 24),
                      child: Text(
                        _error!,
                        textAlign: TextAlign.center,
                        style: TextStyle(color: context.sg.danger),
                      ),
                    )
                  else ...[
                    _SummaryRow(
                        overview: _overview, activeAlerts: _alerts.length),
                    const SizedBox(height: 20),
                    _SectionTitle('Active alerts (${_alerts.length})'),
                    const SizedBox(height: 8),
                    if (_alerts.isEmpty)
                      Text(
                        context.l10n.gaNoActiveAlerts,
                        style: TextStyle(color: context.sg.textSecondary),
                      )
                    else
                      ..._alerts.map(
                        (a) => _AlertCard(
                          alert: a,
                          highlighted: widget.initialAlertId != null &&
                              (a['id'] as num?)?.toInt() ==
                                  widget.initialAlertId,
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
                      (v) {
                        final vid = (v['vehicleId'] as num).toInt();
                        final plate = (v['plateNumber'] ?? '').toString();
                        return _VehicleCard(
                          vehicle: v,
                          busy: _busyVehicleIds.contains(vid),
                          onToggleArm: canManage ? () => _toggleArm(v) : null,
                          onManageContacts: canManage
                              ? () => _openEmergencyContactsSheet(vid, plate)
                              : null,
                          onReportStolen: canReportTheft
                              ? () => _reportVehicleStolen(vid, plate)
                              : null,
                        );
                      },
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
      ('Armed', n('armedVehicles'), context.sg.brand),
      (
        'Alerts',
        '$activeAlerts',
        activeAlerts > 0 ? context.sg.danger : AppColors.success
      ),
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
                  Text(label,
                      style: TextStyle(color: context.sg.textSecondary)),
                ],
              ),
            ),
          ),
      ],
    );
  }
}

class _AlertCard extends StatelessWidget {
  const _AlertCard({
    required this.alert,
    required this.busy,
    this.highlighted = false,
    this.onItWasMe,
  });
  final Map<String, dynamic> alert;
  final bool busy;
  final bool highlighted;
  final VoidCallback? onItWasMe;

  @override
  Widget build(BuildContext context) {
    final level = (alert['riskLevel'] ?? '').toString();
    final color = level == 'Critical'
        ? context.sg.danger
        : level == 'High'
            ? AppColors.warning
            : context.sg.info;
    return Card(
      margin: const EdgeInsets.only(bottom: 10),
      shape: highlighted
          ? RoundedRectangleBorder(
              borderRadius: BorderRadius.circular(12),
              side: BorderSide(color: color, width: 2),
            )
          : null,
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
              context.l10n.gaAlertPlateRisk(
                '${alert['plateNumber'] ?? ''}',
                '${alert['riskScore'] ?? 0}',
              ),
              style: TextStyle(color: context.sg.textSecondary),
            ),
            if (onItWasMe != null) ...[
              const SizedBox(height: 8),
              Align(
                alignment: Alignment.centerRight,
                child: OutlinedButton.icon(
                  onPressed: busy ? null : onItWasMe,
                  icon: const Icon(Icons.verified_user_outlined),
                  label: Text(context.l10n.gaThisWasMe),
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
  const _VehicleCard({
    required this.vehicle,
    this.busy = false,
    this.onToggleArm,
    this.onManageContacts,
    this.onReportStolen,
  });

  final Map<String, dynamic> vehicle;
  final bool busy;
  final VoidCallback? onToggleArm;
  final VoidCallback? onManageContacts;
  final VoidCallback? onReportStolen;

  @override
  Widget build(BuildContext context) {
    final isOnline = vehicle['isOnline'] == true;
    final isArmed = vehicle['isArmed'] == true;
    final status = (vehicle['securityStatus'] ?? 'Protected').toString();

    final (label, color) = !isOnline
        ? ('Offline — not monitored', context.sg.textMuted)
        : status == 'Critical'
            ? ('Critical', context.sg.danger)
            : status == 'Warning'
                ? ('Warning', AppColors.warning)
                : ('Protected', AppColors.success);

    final lat = (vehicle['latitude'] as num?)?.toDouble();
    final lng = (vehicle['longitude'] as num?)?.toDouble();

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
              '${_protectionLabel(vehicle, isArmed)} · '
              'Risk ${vehicle['lastRiskScore'] ?? 0}/100'
              '${lat != null && lng != null ? ' · ${lat.toStringAsFixed(4)}, ${lng.toStringAsFixed(4)}' : ''}',
              style: TextStyle(color: context.sg.textSecondary, fontSize: 13),
            ),
            if (onToggleArm != null || onManageContacts != null) ...[
              const SizedBox(height: 10),
              Row(
                children: [
                  if (onToggleArm != null)
                    Expanded(
                      child: OutlinedButton.icon(
                        onPressed: busy ? null : onToggleArm,
                        icon: Icon(
                          isArmed
                              ? Icons.lock_open_outlined
                              : Icons.lock_outline,
                        ),
                        label: Text(isArmed ? 'Disarm' : 'Arm Now'),
                      ),
                    ),
                  if (onToggleArm != null && onManageContacts != null)
                    const SizedBox(width: 8),
                  if (onManageContacts != null)
                    Expanded(
                      child: OutlinedButton.icon(
                        onPressed: onManageContacts,
                        icon: const Icon(Icons.contacts_outlined),
                        label: Text(context.l10n.gaContacts),
                      ),
                    ),
                ],
              ),
            ],
            if (onReportStolen != null) ...[
              const SizedBox(height: 8),
              SizedBox(
                width: double.infinity,
                child: FilledButton.icon(
                  style: FilledButton.styleFrom(
                    backgroundColor: AppColors.error,
                    foregroundColor: Colors.white,
                  ),
                  onPressed: onReportStolen,
                  icon: const Icon(Icons.report_outlined),
                  label: Text(context.l10n.gaReportStolenButton),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }

  String _protectionLabel(Map<String, dynamic> vehicle, bool isArmed) {
    final mode = (vehicle['armingMode'] as String?) ?? '';
    final autoArmAt = vehicle['autoArmAt'] as String?;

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
    return isArmed ? 'Armed' : 'Not armed';
  }
}
