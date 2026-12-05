import '../../../core/api/api_response.dart';

/// True when the server took a location batch, so the phone may delete it.
///
/// The batch endpoint answers per point: points it refuses for good (no trip
/// running at that time, fix time out of range) come back in `rejected` and are
/// dropped with the rest. A whole-batch failure (`success:false`, e.g. no driver
/// identity) means nothing was stored — keep the batch and retry later. A
/// server error throws before this is reached, which also keeps the batch.
bool locationBatchStored(Object? body) {
  if (body is! Map) return true;
  return !ApiResponseParser.isExplicitFailure(Map<String, dynamic>.from(body));
}

/// Number of points the server refused for good in a batch answer.
int locationBatchRefusedCount(Object? body) {
  if (body is! Map) return 0;
  final data = body['data'] ?? body['Data'];
  if (data is! Map) return 0;
  final rejected = data['rejected'] ?? data['Rejected'];
  return rejected is List ? rejected.length : 0;
}
