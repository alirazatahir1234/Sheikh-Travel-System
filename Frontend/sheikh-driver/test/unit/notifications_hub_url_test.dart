import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/config/app_config.dart';

void main() {
  test('the notifications hub sits beside the tracking hub', () {
    expect(AppConfig.notificationsHubUrl, endsWith('/hubs/notifications'));
    expect(
      AppConfig.notificationsHubUrl.replaceFirst('/notifications', '/tracking'),
      AppConfig.hubBaseUrl,
    );
  });
}
