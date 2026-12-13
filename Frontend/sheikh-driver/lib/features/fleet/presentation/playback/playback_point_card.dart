import 'package:flutter/material.dart';

import '../../domain/fleet_models.dart';
import 'playback_helpers.dart';
import 'playback_map_builder.dart';

/// Dark callout above the playback vehicle: speed and time on top, ignition
/// and the road under it. Positioned by the caller from the marker's screen
/// position; falls back to a fixed spot when that is not known yet.
class PlaybackPointCard extends StatelessWidget {
  const PlaybackPointCard({
    super.key,
    required this.point,
    required this.time,
    required this.overspeedKmh,
  });

  final HistoryReplayPoint point;
  final DateTime time;
  final double overspeedKmh;

  @override
  Widget build(BuildContext context) {
    final over = point.speedKmh >= overspeedKmh;
    final ignition = switch (point.ignition) {
      true => 'Ignition on',
      false => 'Ignition off',
      null => 'Ignition —',
    };
    final road = playbackAddressPrimary(
      point.address,
      lat: point.latitude,
      lng: point.longitude,
    );
    return ConstrainedBox(
      constraints: const BoxConstraints(maxWidth: 220),
      child: Material(
        color: const Color(0xFF0F172A),
        elevation: 6,
        shadowColor: const Color(0x590F172A),
        borderRadius: BorderRadius.circular(12),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(
                '${point.speedKmh.toStringAsFixed(0)} km/h · ${formatPlaybackClock(time)}',
                style: TextStyle(
                  fontSize: 13,
                  fontWeight: FontWeight.w800,
                  color: over ? const Color(0xFFFCA5A5) : Colors.white,
                ),
              ),
              const SizedBox(height: 2),
              Text(
                road.isEmpty ? ignition : '$ignition · $road',
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(
                  fontSize: 10.5,
                  fontWeight: FontWeight.w500,
                  color: Color(0xFFCBD5E1),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
