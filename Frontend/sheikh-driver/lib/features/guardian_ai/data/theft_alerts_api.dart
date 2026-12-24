import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/dio_client.dart';
import '../../../core/time/api_date_parser.dart';

/// One active Guardian AI alert, as the owner's to-do list needs it.
class TheftAlert {
  const TheftAlert({
    required this.id,
    required this.vehicleId,
    required this.plate,
    required this.title,
    required this.time,
  });

  final int id;
  final int vehicleId;
  final String plate;
  final String title;
  final DateTime time;

  factory TheftAlert.fromJson(Map<String, dynamic> json) {
    final plate = (json['plateNumber'] as String? ?? '').trim();
    return TheftAlert(
      id: (json['id'] as num?)?.toInt() ?? 0,
      vehicleId: (json['vehicleId'] as num?)?.toInt() ?? 0,
      plate:
          plate.isEmpty ? (json['vehicleName'] as String? ?? '').trim() : plate,
      title: json['title'] as String? ?? '',
      time: parseApiUtcDate(json['lastEventAt']) ??
          parseApiUtcDate(json['createdAt']) ??
          DateTime.fromMillisecondsSinceEpoch(0, isUtc: true),
    );
  }
}

final theftAlertsApiProvider =
    Provider<TheftAlertsApi>((ref) => TheftAlertsApi(ref.read(dioProvider)));

class TheftAlertsApi {
  TheftAlertsApi(this._dio);
  final Dio _dio;

  Future<List<TheftAlert>> active() async {
    final res = await _dio.get<dynamic>(
      '/guardian-ai/alerts',
      queryParameters: {'status': 'Active'},
    );
    // This controller answers with a plain list, or one inside {data: …}.
    var body = res.data;
    if (body is Map) body = body['data'] ?? body['items'];
    if (body is Map) body = body['items'];
    if (body is! List) {
      throw const FormatException('Guardian alerts: list expected');
    }
    return body
        .whereType<Map<dynamic, dynamic>>()
        .map((e) => TheftAlert.fromJson(Map<String, dynamic>.from(e)))
        .toList();
  }
}
