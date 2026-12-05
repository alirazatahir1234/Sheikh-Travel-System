import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/navigation/utils/external_maps.dart';
import 'package:sheikh_go_driver/features/trips/domain/trip_model.dart';

/// Mobile audit M031 / M032 / M033: the navigation screen's label, target,
/// step button and Maps fallback all follow the leg the trip is on.
Trip _trip({
  required int lifecycle,
  required List<String> next,
  bool pickup = true,
  bool drop = true,
}) =>
    Trip.fromJson({
      'id': 1,
      'tripId': 1,
      'bookingNumber': 'BK-1',
      'customerName': 'C',
      'routeName': 'R',
      'pickupTime': '2026-12-01T08:00:00Z',
      'status': 3,
      'statusName': 'Started',
      'totalAmount': 0,
      'lifecycleStatus': lifecycle,
      'nextActions': next,
      if (pickup) 'pickupLatitude': 31.5,
      if (pickup) 'pickupLongitude': 74.3,
      if (drop) 'dropLatitude': 31.6,
      if (drop) 'dropLongitude': 74.4,
    });

void main() {
  group('navigation leg', () {
    test('driving to pickup and at pickup head to the pickup', () {
      // The old label said "Drop-off" for these (isStarted) while the map
      // went to the pickup.
      expect(
          _trip(lifecycle: 5, next: ['Arrived', 'Onboard']).navigatesToDropoff,
          isFalse);
      expect(
          _trip(lifecycle: 6, next: ['Onboard']).navigatesToDropoff, isFalse);
    });

    test('enroute heads to the drop-off', () {
      expect(
          _trip(lifecycle: 7, next: ['Complete']).navigatesToDropoff, isTrue);
    });

    test('falls back to the point that has coordinates', () {
      expect(
        _trip(lifecycle: 5, next: ['Arrived'], pickup: false)
            .navigatesToDropoff,
        isTrue,
      );
      expect(
        _trip(lifecycle: 7, next: ['Complete'], drop: false).navigatesToDropoff,
        isFalse,
      );
    });
  });

  group('next step', () {
    test('follows the lifecycle, like the trip screen button', () {
      expect(_trip(lifecycle: 3, next: ['Accept', 'Reject']).nextStepAction,
          'Accept');
      expect(_trip(lifecycle: 5, next: ['Arrived', 'Onboard']).nextStepAction,
          'Arrived');
      expect(_trip(lifecycle: 6, next: ['Onboard']).nextStepAction, 'Onboard');
      expect(
          _trip(lifecycle: 7, next: ['Complete']).nextStepAction, 'Complete');
      expect(_trip(lifecycle: 9, next: []).nextStepAction, isNull);
    });
  });

  group('Google Maps links', () {
    const tripLink =
        'https://www.google.com/maps/dir/?api=1&origin=PICKUP&destination=DROP';

    test('the current target is tried before the server trip link', () {
      final uris = ExternalMapsLauncher.googleMapsUris(
        originLat: 31.0,
        originLng: 74.0,
        destLat: 31.5,
        destLng: 74.3,
        fallbackUrl: tripLink,
        android: true,
        ios: false,
      );
      expect(uris.first.toString(), 'google.navigation:q=31.5,74.3&mode=d');
      expect(uris[1].queryParameters['destination'], '31.5,74.3');
      expect(uris.last.toString(), tripLink);
    });

    test('iOS tries the Google Maps app first', () {
      final uris = ExternalMapsLauncher.googleMapsUris(
        originLat: null,
        originLng: null,
        destLat: 31.5,
        destLng: 74.3,
        android: false,
        ios: true,
      );
      expect(uris.first.scheme, 'comgooglemaps');
      expect(uris, hasLength(2));
    });
  });
}
