/// Command Center rules the mobile app shares with the web console (design pages 5, 6 and 10).
/// Pure functions — the API checks the same things and has the final say.
library;

/// Reasons offered for Immobilise (design page 6).
const immobiliseReasons = <String>[
  'Theft / unauthorised use',
  'Unpaid rental',
  'Recovery',
  'Other',
];

/// Plain-language status names, the same as the web console.
String commandStatusLabel(String status) {
  switch (status) {
    case 'PendingApproval':
      return 'Awaiting approval';
    case 'armed':
      return 'Armed';
    case 'pending':
      return 'Queued';
    case 'sent':
      return 'Sent';
    case 'acknowledged':
      return 'Confirmed';
    case 'failed':
      return 'Failed';
    case 'timeout':
      return 'No reply';
    case 'cancelled':
      return 'Cancelled';
    case 'expired':
      return 'Expired';
    case 'not_configured':
      return 'Not delivered';
    default:
      return status;
  }
}

/// Still on its way: can be cancelled, and a Restore engine supersedes it.
bool isCommandOpen(String status) =>
    status == 'PendingApproval' || status == 'armed' || status == 'pending';

/// The typed plate must match the vehicle's plate; case and spaces do not matter.
bool plateMatches(String typed, String plate) {
  String norm(String v) => v.replaceAll(RegExp(r'\s+'), '').toUpperCase();
  return plate.trim().isNotEmpty && norm(typed) == norm(plate);
}

/// Why the Immobilise request cannot be sent yet, or null when it can.
String? immobiliseProblem({
  required String? reason,
  required String note,
  required String typedPlate,
  required String plate,
}) {
  if (reason == null || reason.isEmpty) return 'Choose a reason.';
  if (reason == 'Other' && note.trim().isEmpty) {
    return 'Write a note for "Other".';
  }
  if (plate.trim().isNotEmpty && !plateMatches(typedPlate, plate)) {
    return 'Type the plate $plate to confirm.';
  }
  return null;
}

/// Speed interlock as the app explains it: a vehicle at or above the limit,
/// or with no fresh position, is armed — sent once it is slow enough.
bool willBeArmed({
  required double? speedKmh,
  required DateTime? lastFix,
  required DateTime now,
  double limitKmh = 10,
  Duration maxFixAge = const Duration(minutes: 10),
}) {
  if (lastFix == null || speedKmh == null) return true;
  if (now.difference(lastFix) > maxFixAge) return true;
  return speedKmh >= limitKmh;
}

/// Engine state the Immobiliser banner shows (design page 7).
enum EngineControlState { normal, awaitingApproval, armed, queued, immobilised }

/// Reads the newest engine command (Immobilise or Restore) of a vehicle.
/// [commands] are (commandType, status, requestedAt) in any order.
EngineControlState engineControlState(
  Iterable<({String type, String status, DateTime requestedAt})> commands,
) {
  final engine = commands
      .where((c) => c.type == 'engineStop' || c.type == 'engineResume')
      .toList()
    ..sort((a, b) => b.requestedAt.compareTo(a.requestedAt));
  for (final c in engine) {
    // A closed command that did not reach the tracker says nothing about the
    // engine; look at the one before it.
    if (const {'failed', 'timeout', 'cancelled', 'expired', 'not_configured'}
        .contains(c.status)) {
      continue;
    }
    if (c.type == 'engineResume') return EngineControlState.normal;
    switch (c.status) {
      case 'PendingApproval':
        return EngineControlState.awaitingApproval;
      case 'armed':
        return EngineControlState.armed;
      case 'pending':
        return EngineControlState.queued;
      case 'sent':
      case 'acknowledged':
        return EngineControlState.immobilised;
    }
  }
  return EngineControlState.normal;
}
