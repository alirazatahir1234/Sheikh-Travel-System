import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../data/fuel_management_api.dart';
import '../domain/fuel_management_models.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';
import '../../../shared/widgets/sg_ui.dart';

class FuelHistoryScreen extends ConsumerStatefulWidget {
  const FuelHistoryScreen({super.key, required this.vehicleId});
  final int vehicleId;

  @override
  ConsumerState<FuelHistoryScreen> createState() => _FuelHistoryScreenState();
}

class _FuelHistoryScreenState extends ConsumerState<FuelHistoryScreen>
    with SingleTickerProviderStateMixin {
  late TabController _tabCtrl;
  List<FuelReading> _readings = [];
  List<FuelRefillEvent> _refills = [];
  bool _loadingReadings = true;
  bool _loadingRefills = true;
  String? _readingsError;
  String? _refillsError;

  @override
  void initState() {
    super.initState();
    _tabCtrl = TabController(length: 2, vsync: this);
    _loadReadings();
    _loadRefills();
  }

  @override
  void dispose() {
    _tabCtrl.dispose();
    super.dispose();
  }

  Future<void> _loadReadings() async {
    try {
      final api = ref.read(fuelManagementApiProvider);
      final readings = await api.getVehicleFuelHistory(widget.vehicleId);
      if (mounted)
        setState(() {
          _readings = readings;
          _readingsError = null;
          _loadingReadings = false;
        });
    } catch (e) {
      if (mounted) {
        setState(() {
          _readingsError = ErrorHandler.message(e);
          _loadingReadings = false;
        });
      }
    }
  }

  Future<void> _loadRefills() async {
    try {
      final api = ref.read(fuelManagementApiProvider);
      final refills = await api.getRefillEvents(vehicleId: widget.vehicleId);
      if (mounted)
        setState(() {
          _refills = refills;
          _refillsError = null;
          _loadingRefills = false;
        });
    } catch (e) {
      if (mounted) {
        setState(() {
          _refillsError = ErrorHandler.message(e);
          _loadingRefills = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: Text(context.l10n.fuelHistory),
        bottom: TabBar(
          controller: _tabCtrl,
          // Two tabs share a 360 dp row: room for the label, not for padding.
          labelPadding: const EdgeInsets.symmetric(horizontal: 4),
          tabs: const [
            Tab(text: 'Readings'),
            Tab(text: 'Refueling Events'),
          ],
        ),
      ),
      body: TabBarView(
        controller: _tabCtrl,
        children: [
          _buildReadingsTab(),
          _buildRefillsTab(),
        ],
      ),
    );
  }

  Widget _buildReadingsTab() {
    if (_loadingReadings)
      return const Center(child: CircularProgressIndicator());
    if (_readings.isEmpty && _readingsError != null) {
      return SgErrorView(message: _readingsError!, onRetry: _loadReadings);
    }
    if (_readings.isEmpty) {
      return Center(child: Text(context.l10n.fuelNoReadings));
    }
    return RefreshIndicator(
      onRefresh: _loadReadings,
      child: ListView.builder(
        padding: const EdgeInsets.all(12),
        itemCount: _readings.length,
        itemBuilder: (_, i) {
          final r = _readings[i];
          return Card(
            child: ListTile(
              leading: Icon(
                r.ignitionStatus == true ? Icons.power : Icons.power_off,
                color: r.ignitionStatus == true ? Colors.green : Colors.grey,
              ),
              title: Text(
                r.calibratedLiters != null
                    ? '${r.calibratedLiters!.toStringAsFixed(1)} L (${r.fuelPercentage?.toStringAsFixed(0) ?? "—"}%)'
                    : 'Raw: ${r.rawValue.toStringAsFixed(2)}',
                style: const TextStyle(fontWeight: FontWeight.w600),
              ),
              subtitle: Text(
                DateFormat('dd MMM yyyy, HH:mm:ss')
                    .format(r.deviceTimestamp.toLocal()),
              ),
              trailing: Text(r.readingSource,
                  style: const TextStyle(fontSize: 11, color: Colors.grey)),
            ),
          );
        },
      ),
    );
  }

  Widget _buildRefillsTab() {
    if (_loadingRefills)
      return const Center(child: CircularProgressIndicator());
    if (_refills.isEmpty && _refillsError != null) {
      return SgErrorView(message: _refillsError!, onRetry: _loadRefills);
    }
    if (_refills.isEmpty) {
      return Center(child: Text(context.l10n.fuelNoRefills));
    }
    return RefreshIndicator(
      onRefresh: _loadRefills,
      child: ListView.builder(
        padding: const EdgeInsets.all(12),
        itemCount: _refills.length,
        itemBuilder: (_, i) {
          final e = _refills[i];
          return Card(
            child: ListTile(
              leading: const CircleAvatar(
                backgroundColor: Colors.green,
                child: Icon(Icons.local_gas_station, color: Colors.white),
              ),
              title: Text(
                '+${e.fuelAddedLiters.toStringAsFixed(1)} L',
                style: const TextStyle(
                    fontWeight: FontWeight.bold, color: Colors.green),
              ),
              subtitle: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                      '${e.previousLevelLiters.toStringAsFixed(0)} → ${e.newLevelLiters.toStringAsFixed(0)} L'),
                  Text(DateFormat('dd MMM yyyy, HH:mm')
                      .format(e.eventTime.toLocal())),
                  if (e.locationAddress != null)
                    Text(e.locationAddress!,
                        style: const TextStyle(fontSize: 12)),
                ],
              ),
              trailing: _verificationChip(e.verificationStatus),
              isThreeLine: true,
            ),
          );
        },
      ),
    );
  }

  Widget _verificationChip(String status) {
    Color color;
    switch (status.toLowerCase()) {
      case 'verified':
        color = Colors.green;
        break;
      case 'disputed':
        color = Colors.red;
        break;
      default:
        color = Colors.orange;
    }
    return Chip(
      label: Text(status, style: TextStyle(fontSize: 11, color: color)),
      backgroundColor: color.withOpacity(0.1),
      side: BorderSide.none,
      padding: EdgeInsets.zero,
      visualDensity: VisualDensity.compact,
    );
  }
}
