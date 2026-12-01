import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/dio_client.dart';
import '../../auth/data/auth_repository.dart';
import '../domain/notification_models.dart';
import '../../../core/api/api_response.dart';
import '../../../core/errors/app_exception.dart';

final notificationsApiProvider = Provider<NotificationsApi>((ref) {
  return NotificationsApi(
    ref.read(dioProvider),
    () => ref.read(fleetSessionProvider)?.isDriverOnly ?? true,
  );
});

class NotificationsApi {
  NotificationsApi(this._dio, this._isDriverOnly);
  final Dio _dio;
  final bool Function() _isDriverOnly;

  bool get _driver => _isDriverOnly();

  String get _listPath =>
      _driver ? ApiEndpoints.notifications : ApiEndpoints.staffNotifications;
  String get _unreadPath => _driver
      ? ApiEndpoints.notificationsUnreadCount
      : ApiEndpoints.staffNotificationsUnreadCount;
  String get _readPath => _driver
      ? ApiEndpoints.notificationsRead
      : ApiEndpoints.staffNotificationsRead;
  String get _archivePath => _driver
      ? ApiEndpoints.notificationsArchive
      : ApiEndpoints.staffNotificationsArchive;
  String get _restorePath => _driver
      ? ApiEndpoints.notificationsRestore
      : ApiEndpoints.staffNotificationsRestore;
  String _byId(int id) => _driver
      ? ApiEndpoints.notificationById(id)
      : ApiEndpoints.staffNotificationById(id);

  Future<List<AppNotification>> list({
    bool archived = false,
    bool? unreadOnly,
    String? module,
    int page = 1,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      _listPath,
      queryParameters: {
        'page': page,
        'pageSize': 50,
        'archived': archived,
        if (unreadOnly != null) 'unreadOnly': unreadOnly,
        if (module != null && module.isNotEmpty) 'module': module,
      },
    );
    return ApiResponseParser.pagedItems(res.data)
        .map(AppNotification.fromJson)
        .toList();
  }

  Future<int> unreadCount() async {
    final res = await _dio.get<Map<String, dynamic>>(_unreadPath);
    ApiResponseParser.ensureSuccess(res.data);
    try {
      return ApiResponseParser.dataInt(res.data);
    } on ValidationException {
      return 0;
    }
  }

  Future<void> markRead(List<int>? ids) async {
    // Always send a JSON array. null → [] (mark all); avoids empty-body binding failures.
    await _dio.put<dynamic>(_readPath, data: ids ?? const <int>[]);
  }

  Future<void> archive(List<int> ids) async {
    await _dio.post<dynamic>(_archivePath, data: {'ids': ids});
  }

  Future<void> restore(List<int> ids) async {
    await _dio.post<dynamic>(_restorePath, data: {'ids': ids});
  }

  Future<void> delete(int id) async {
    await _dio.delete<dynamic>(_byId(id));
  }
}
