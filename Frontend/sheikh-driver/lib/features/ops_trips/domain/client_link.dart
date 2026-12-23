import '../../../core/config/app_config.dart';
import '../../../core/time/api_date_parser.dart';

/// The public page is served by the API itself, so a relative `/t/<token>`
/// belongs to the API's address, not to the ERP website.
String clientLinkUrl(String publicPath, {String? origin}) {
  final path = publicPath.trim();
  if (path.startsWith('http://') || path.startsWith('https://')) return path;
  final base = (origin ?? AppConfig.apiOrigin).replaceFirst(RegExp(r'/+$'), '');
  return path.startsWith('/') ? '$base$path' : '$base/$path';
}

/// A customer's live tracking link for one trip.
class ClientLink {
  const ClientLink({required this.id, required this.expiresAt, this.url});

  final int id;
  final DateTime? expiresAt;

  /// Null when the server can no longer show the token again.
  final String? url;

  /// Row of `GET /gps/client-tracking-links`.
  factory ClientLink.fromListJson(Map<String, dynamic> json) {
    final path = json['publicPath'] as String?;
    return ClientLink(
      id: (json['id'] as num?)?.toInt() ?? 0,
      expiresAt: parseApiUtcDate(json['expiresAt']),
      url: path == null || path.isEmpty ? null : clientLinkUrl(path),
    );
  }

  /// Reply of `POST /gps/client-tracking-links`.
  factory ClientLink.fromCreatedJson(Map<String, dynamic> json) => ClientLink(
        id: (json['linkId'] as num?)?.toInt() ?? 0,
        expiresAt: parseApiUtcDate(json['expiresAt']),
        url: clientLinkUrl(json['publicUrl'] as String? ?? ''),
      );
}
