import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../data/fuel_management_api.dart';
import '../domain/fuel_management_models.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';
import '../../../shared/widgets/sg_ui.dart';

class FuelLevelScreen extends ConsumerStatefulWidget {
  const FuelLevelScreen({super.key, required this.vehicleId});
  final int vehicleId;

  @override
  ConsumerState<FuelLevelScreen> createState() => _FuelLevelScreenState();
}

class _FuelLevelScreenState extends ConsumerState<FuelLevelScreen> {
  VehicleFuelStatus? _status;
  bool _loading = true;
  String? _error;
  Timer? _refreshTimer;

  @override
  void initState() {
    super.initState();
    _load();
    _refreshTimer = Timer.periodic(
      const Duration(seconds: 30),
      (_) => _load(),
    );
  }

  @override
  void dispose() {
    _refreshTimer?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final api = ref.read(fuelManagementApiProvider);
      final status = await api.getMyVehicleFuelCurrent(widget.vehicleId);
      if (mounted)
        setState(() {
          _status = status;
          _loading = false;
          _error = null;
        });
    } catch (e) {
      if (mounted) {
        setState(() {
          _loading = false;
          _error = ErrorHandler.message(e);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(context.l10n.fuelCurrentLevel)),
      body: _loading
          ? const Center(child: CircularProgressIndicator())
          : _status == null
              ? _error != null
                  ? SgErrorView(message: _error!, onRetry: _load)
                  : Center(child: Text(context.l10n.fuelNoData))
              : RefreshIndicator(
                  onRefresh: _load,
                  child: ListView(
                    padding: const EdgeInsets.all(24),
                    children: [
                      // Fuel gauge
                      Center(child: _buildGauge(theme)),
                      const SizedBox(height: 24),

                      // Vehicle info
                      Card(
                        child: Padding(
                          padding: const EdgeInsets.all(16),
                          child: Column(
                            children: [
                              _infoRow(
                                  'Vehicle',
                                  _status!.vehicleRegistration ??
                                      _status!.vehicleName),
                              _infoRow('Tank Capacity',
                                  '${_status!.tankCapacityLiters.toStringAsFixed(0)} L'),
                              _infoRow(
                                  'Current Level',
                                  _status!.currentFuelLiters != null
                                      ? '${_status!.currentFuelLiters!.toStringAsFixed(1)} L'
                                      : 'No data'),
                              _infoRow(
                                  'Fuel %',
                                  _status!.fuelPercentage != null
                                      ? '${_status!.fuelPercentage!.toStringAsFixed(0)}%'
                                      : '—'),
                              _infoRow(
                                  'Ignition',
                                  _status!.ignitionStatus == true
                                      ? 'ON'
                                      : 'OFF'),
                              _infoRow(
                                  'Last Update',
                                  _status!.lastFuelUpdate != null
                                      ? DateFormat('dd MMM yyyy, HH:mm')
                                          .format(_status!.lastFuelUpdate!.toLocal())
                                      : '—'),
                              _infoRow('Status', _status!.status),
                            ],
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
    );
  }

  Widget _buildGauge(ThemeData theme) {
    final pct = (_status?.fuelPercentage ?? 0) / 100;
    final color = pct < 0.15
        ? Colors.red
        : pct < 0.30
            ? Colors.orange
            : Colors.green;

    return SizedBox(
      width: 200,
      height: 200,
      child: Stack(
        alignment: Alignment.center,
        children: [
          SizedBox(
            width: 180,
            height: 180,
            child: CircularProgressIndicator(
              value: pct,
              strokeWidth: 14,
              backgroundColor: Colors.grey.shade200,
              valueColor: AlwaysStoppedAnimation(color),
            ),
          ),
          Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(
                _status?.currentFuelLiters != null
                    ? '${_status!.currentFuelLiters!.toStringAsFixed(0)}'
                    : '—',
                style: theme.textTheme.headlineLarge
                    ?.copyWith(fontWeight: FontWeight.bold),
              ),
              Text(context.l10n.liters,
                  style:
                      theme.textTheme.bodyMedium?.copyWith(color: Colors.grey)),
              Text(
                _status?.fuelPercentage != null
                    ? '${_status!.fuelPercentage!.toStringAsFixed(0)}%'
                    : '',
                style: theme.textTheme.titleMedium
                    ?.copyWith(color: color, fontWeight: FontWeight.w600),
              ),
            ],
          ),
        ],
      ),
    );
  }

  Widget _infoRow(String label, String value) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 6),
      child: Row(
        mainAxisAlignment: MainAxisAlignment.spaceBetween,
        children: [
          Text(label, style: const TextStyle(color: Colors.grey)),
          Text(value, style: const TextStyle(fontWeight: FontWeight.w500)),
        ],
      ),
    );
  }
}
