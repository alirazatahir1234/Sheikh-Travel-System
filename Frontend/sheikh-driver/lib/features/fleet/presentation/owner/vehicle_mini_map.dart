import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';

import '../../domain/fleet_models.dart';
import '../widgets/vehicle_pulse_icons.dart';

/// Still picture of the map with one vehicle on it. It takes no touches, so a
/// finger on it scrolls the page.
class VehicleMiniMap extends StatefulWidget {
  const VehicleMiniMap({super.key, required this.vehicle});

  /// Must have a position (`hasMapCoords`).
  final FleetVehicleLocation vehicle;

  @override
  State<VehicleMiniMap> createState() => _VehicleMiniMapState();
}

class _VehicleMiniMapState extends State<VehicleMiniMap> {
  GoogleMapController? _map;
  BitmapDescriptor? _icon;
  FleetTrackStatus? _iconStatus;

  LatLng get _at => LatLng(widget.vehicle.latitude!, widget.vehicle.longitude!);

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    unawaited(_loadIcon());
  }

  @override
  void didUpdateWidget(VehicleMiniMap old) {
    super.didUpdateWidget(old);
    unawaited(_loadIcon());
    if (old.vehicle.latitude != widget.vehicle.latitude ||
        old.vehicle.longitude != widget.vehicle.longitude) {
      unawaited(_follow());
    }
  }

  Future<void> _loadIcon() async {
    final status = widget.vehicle.status;
    if (status == _iconStatus) return;
    _iconStatus = status;
    final icon = await VehiclePulseIcons.iconFor(
      status,
      devicePixelRatio: MediaQuery.devicePixelRatioOf(context),
      selected: true,
    );
    if (mounted && status == _iconStatus) setState(() => _icon = icon);
  }

  Future<void> _follow() async {
    try {
      await _map?.moveCamera(CameraUpdate.newLatLng(_at));
    } catch (_) {
      // The map was closed while it was moving.
    }
  }

  @override
  Widget build(BuildContext context) {
    final v = widget.vehicle;
    return IgnorePointer(
      child: GoogleMap(
        initialCameraPosition: CameraPosition(target: _at, zoom: 15),
        liteModeEnabled: defaultTargetPlatform == TargetPlatform.android,
        myLocationButtonEnabled: false,
        zoomControlsEnabled: false,
        mapToolbarEnabled: false,
        compassEnabled: false,
        scrollGesturesEnabled: false,
        zoomGesturesEnabled: false,
        tiltGesturesEnabled: false,
        rotateGesturesEnabled: false,
        markers: {
          if (_icon != null)
            Marker(
              markerId: MarkerId('v${v.vehicleId}'),
              position: _at,
              icon: _icon!,
              anchor: const Offset(0.5, 0.5),
              flat: true,
              rotation: VehiclePulseIcons.rotatesWithHeading(v.status)
                  ? v.heading ?? 0
                  : 0,
            ),
        },
        onMapCreated: (c) {
          _map = c;
          // It may have moved while the map was opening.
          unawaited(_follow());
        },
      ),
    );
  }
}
