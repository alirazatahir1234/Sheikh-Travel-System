import 'dart:convert';
import 'package:hive/hive.dart';
import '../models/cargo_clearance_models.dart';

/// Offline-first queue for CargoClearance mobile writes (status updates & POD).
/// Stores only non-PII operational payloads (no CNIC, no exact coordinates).
class CargoOfflineQueue {
  static const boxName = 'cargo_clearance_offline_queue';

  Future<Box<String>> _openBox() async {
    if (Hive.isBoxOpen(boxName)) {
      return Hive.box<String>(boxName);
    }
    return Hive.openBox<String>(boxName);
  }

  Future<void> enqueue(CargoOfflineAction action) async {
    final box = await _openBox();
    await box.put(action.id, jsonEncode(action.toJson()));
  }

  Future<List<CargoOfflineAction>> getAll() async {
    final box = await _openBox();
    return box.toMap().entries.map((entry) {
      final decoded = jsonDecode(entry.value);
      if (decoded is! Map<String, dynamic>) {
        throw const FormatException('Invalid Cargo offline queue record.');
      }
      final action = CargoOfflineAction.fromJson(decoded);
      if (action.id != entry.key) {
        throw const FormatException(
            'Cargo offline queue key does not match record id.');
      }
      return action;
    }).toList();
  }

  Future<CargoOfflineQueueSummary> summary() async {
    final actions = await getAll();
    return CargoOfflineQueueSummary(
      pending: actions.where((action) => action.status == 'pending').length,
      needsAttention:
          actions.where((action) => action.status != 'pending').length,
    );
  }

  Future<int> pendingCount() async {
    final result = await summary();
    return result.pending + result.needsAttention;
  }

  Future<void> update(CargoOfflineAction action) async {
    final box = await _openBox();
    await box.put(action.id, jsonEncode(action.toJson()));
  }

  Future<void> remove(String id) async {
    final box = await _openBox();
    await box.delete(id);
  }
}

class CargoOfflineQueueSummary {
  const CargoOfflineQueueSummary({
    required this.pending,
    required this.needsAttention,
  });

  final int pending;
  final int needsAttention;
}
