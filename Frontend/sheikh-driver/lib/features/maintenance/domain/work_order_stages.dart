/// The six work order stages of the maintenance redesign (API: WorkOrderStages). Every stage has a gate on the
/// server; the app only moves one stage at a time and shows what the gate is missing.
library;

const workOrderStages = <String>['Requested', 'Approved', 'Scheduled', 'InShop', 'QaCheck', 'Closed'];

String workOrderStageLabel(String stage) {
  switch (stage) {
    case 'Requested':
      return 'Requested';
    case 'Approved':
      return 'Approved';
    case 'Scheduled':
      return 'Scheduled';
    case 'InShop':
      return 'In shop';
    case 'QaCheck':
      return 'QA check';
    case 'Closed':
      return 'Closed';
    case 'Cancelled':
      return 'Cancelled';
    default:
      return stage;
  }
}

bool isWorkOrderOpen(String stage) =>
    workOrderStages.contains(stage) && stage != 'Closed';

/// The stage after [stage], or null at Closed / Cancelled.
String? nextWorkOrderStage(String stage) {
  final i = workOrderStages.indexOf(stage);
  return i >= 0 && i < workOrderStages.length - 1 ? workOrderStages[i + 1] : null;
}

/// A move the server's stage gate refused, with what is missing (shown as it is).
class StageGateRefusal implements Exception {
  const StageGateRefusal(this.message, this.missing);

  final String message;
  final List<String> missing;

  @override
  String toString() => missing.isEmpty ? message : '$message ${missing.join(' ')}';

  /// The refusal in an API envelope (`success: false`), or null when the call succeeded.
  static StageGateRefusal? fromEnvelope(Map<String, dynamic>? body) {
    if (body == null || body['success'] != false) return null;
    final raw = body['errors'];
    final missing = raw is List ? raw.map((e) => e.toString()).where((e) => e.isNotEmpty).toList() : <String>[];
    final message = body['message']?.toString().trim();
    return StageGateRefusal(message == null || message.isEmpty ? 'This move is not allowed.' : message, missing);
  }
}
