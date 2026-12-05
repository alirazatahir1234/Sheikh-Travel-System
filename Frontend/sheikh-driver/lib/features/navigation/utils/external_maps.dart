import 'dart:io';
import 'package:flutter/foundation.dart';
import 'package:url_launcher/url_launcher.dart';

/// External turn-by-turn — same pattern as ERP trip detail `googleDirectionsUrl`.
class ExternalMapsLauncher {
  ExternalMapsLauncher._();

  static Future<bool> openUrl(String url) => _launch(Uri.parse(url));

  static Future<bool> openGoogleMaps({
    required double? originLat,
    required double? originLng,
    required double destLat,
    required double destLng,
    String? destLabel,
    String? fallbackUrl,
  }) async {
    final uris = googleMapsUris(
      originLat: originLat,
      originLng: originLng,
      destLat: destLat,
      destLng: destLng,
      fallbackUrl: fallbackUrl,
      android: !kIsWeb && Platform.isAndroid,
      ios: !kIsWeb && Platform.isIOS,
    );
    for (final uri in uris) {
      if (await _launch(uri)) return true;
    }
    return false;
  }

  /// URLs to try, in order: the native app, then the web link — both to the
  /// current target — and only then [fallbackUrl]. The server's trip link is
  /// always pickup → drop-off, so trying it first sent a driver heading to
  /// pickup (or already past it) to the wrong leg.
  @visibleForTesting
  static List<Uri> googleMapsUris({
    required double? originLat,
    required double? originLng,
    required double destLat,
    required double destLng,
    String? fallbackUrl,
    required bool android,
    required bool ios,
  }) {
    final dest = '$destLat,$destLng';
    final origin = (originLat != null && originLng != null)
        ? '$originLat,$originLng'
        : null;
    return [
      // Prefer native turn-by-turn intents over browser / web URLs.
      if (android) Uri.parse('google.navigation:q=$dest&mode=d'),
      if (ios)
        Uri.parse(
          origin == null
              ? 'comgooglemaps://?daddr=$dest&directionsmode=driving'
              : 'comgooglemaps://?saddr=$origin&daddr=$dest&directionsmode=driving',
        ),
      Uri.parse(
        origin == null
            ? 'https://www.google.com/maps/dir/?api=1&destination=$dest&travelmode=driving'
            : 'https://www.google.com/maps/dir/?api=1&origin=$origin&destination=$dest&travelmode=driving',
      ),
      if (fallbackUrl != null && fallbackUrl.isNotEmpty) Uri.parse(fallbackUrl),
    ];
  }

  static Future<bool> openAppleMaps({
    required double destLat,
    required double destLng,
    double? originLat,
    double? originLng,
  }) async {
    final dest = '$destLat,$destLng';
    final uri = (originLat != null && originLng != null)
        ? Uri.parse(
            'https://maps.apple.com/?saddr=$originLat,$originLng&daddr=$dest&dirflg=d',
          )
        : Uri.parse('https://maps.apple.com/?daddr=$dest&dirflg=d');
    return _launch(uri);
  }

  static Future<bool> openWaze({
    required double destLat,
    required double destLng,
  }) async {
    final app = Uri.parse('waze://?ll=$destLat,$destLng&navigate=yes');
    if (await _launch(app)) return true;
    return _launch(Uri.parse(
      'https://waze.com/ul?ll=$destLat%2C$destLng&navigate=yes',
    ));
  }

  static Future<bool> _launch(Uri uri) async {
    try {
      // canLaunchUrl is unreliable for custom schemes (google.navigation:).
      return await launchUrl(uri, mode: LaunchMode.externalApplication);
    } catch (_) {
      return false;
    }
  }
}
