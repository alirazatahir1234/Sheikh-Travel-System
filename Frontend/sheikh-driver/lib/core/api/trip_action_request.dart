import 'dart:convert';

import 'api_endpoints.dart';

/// One driver trip action as an HTTP request, shared by the online call and
/// the offline replay so both send exactly the same thing.
///
/// - [kind] (`trip` / `booking`) tells the server what [id] names. Older
///   queued items have none, and the server then guesses as before.
/// - Reject sends its reason, and Complete its optional remarks, as a JSON
///   string: the API reads a `[FromBody] string`, so raw text was refused.
({String path, String? body}) tripActionRequest({
  required int id,
  required String action,
  String? kind,
  String? note,
}) {
  final base = switch (action) {
    'Accept' => ApiEndpoints.acceptTrip(id),
    'Start' => ApiEndpoints.startTrip(id),
    'Arrived' => ApiEndpoints.arrivedTrip(id),
    'Onboard' => ApiEndpoints.onboardTrip(id),
    'Complete' => ApiEndpoints.completeTrip(id),
    'Reject' => ApiEndpoints.rejectTrip(id),
    _ => throw ArgumentError('Unknown trip action: $action'),
  };
  final path = kind == null ? base : '$base?kind=$kind';
  final trimmed = note?.trim();
  final body = switch (action) {
    'Reject' => jsonEncode(trimmed ?? ''),
    'Complete' when trimmed != null && trimmed.isNotEmpty =>
      jsonEncode(trimmed),
    _ => null,
  };
  return (path: path, body: body);
}
