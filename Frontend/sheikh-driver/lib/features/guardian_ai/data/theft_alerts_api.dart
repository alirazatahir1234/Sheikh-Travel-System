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

  /// [company]: the one a platform admin has chosen. Guardian AI does not read
  /// it from the header as the other calls do, and would answer for every
  /// company. The server ignores it for all other accounts.
  Future<List<TheftAlert>> active({int? company}) async {
    final res = await _dio.get<List<dynamic>>(
      '/guardian-ai/alerts',
      queryParameters: {
        'status': 'Active',
        if (company != null) 'tenantId': company,
      },
    );
    // This controller answers with a plain list, without the usual envelope.
    final rows = res.data;
    if (rows == null) {
      throw const FormatException('Guardian alerts: list expected');
    }
    return rows
        .whereType<Map<dynamic, dynamic>>()
        .map((e) => TheftAlert.fromJson(Map<String, dynamic>.from(e)))
        .toList();
  }
}
