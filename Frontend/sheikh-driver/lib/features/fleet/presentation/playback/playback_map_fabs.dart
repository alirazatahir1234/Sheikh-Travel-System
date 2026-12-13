import 'package:flutter/material.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';

import '../../../../core/constants/app_theme.dart';
import '../../../../core/l10n/l10n.dart';

/// Always-visible map controls: Zoom+, Zoom−, Center, Layers / Fit.
class PlaybackMapFabs extends StatelessWidget {
  const PlaybackMapFabs({
    super.key,
    required this.bottom,
    required this.onZoomIn,
    required this.onZoomOut,
    required this.onCenter,
    required this.onMapType,
    required this.onFitRoute,
    required this.mapType,
    this.visible = true,
  });

  final double bottom;
  final VoidCallback onZoomIn;
  final VoidCallback onZoomOut;
  final VoidCallback onCenter;
  final ValueChanged<MapType> onMapType;
  final VoidCallback onFitRoute;
  final MapType mapType;
  final bool visible;

  @override
  Widget build(BuildContext context) {
    return Positioned(
      right: 12,
      bottom: bottom,
      child: AnimatedOpacity(
        opacity: visible ? 1 : 0,
        duration: const Duration(milliseconds: 220),
        child: IgnorePointer(
          ignoring: !visible,
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              _MapFab(
                  icon: Icons.add,
                  tooltip: context.l10n.zoomIn,
                  onPressed: onZoomIn),
              const SizedBox(height: 10),
              _MapFab(
                icon: Icons.remove,
                tooltip: context.l10n.zoomOut,
                onPressed: onZoomOut,
              ),
              const SizedBox(height: 10),
              _MapFab(
                icon: Icons.my_location,
                tooltip: context.l10n.recenterVehicle,
                onPressed: onCenter,
              ),
              const SizedBox(height: 10),
              _MapFab(
                icon: Icons.fit_screen_rounded,
                tooltip: context.l10n.fitRoute,
                onPressed: onFitRoute,
              ),
              const SizedBox(height: 10),
              PopupMenuButton<String>(
                tooltip: context.l10n.mapLayers,
                offset: const Offset(-8, 0),
                position: PopupMenuPosition.under,
                onSelected: (v) {
                  switch (v) {
                    case 'standard':
                      onMapType(MapType.normal);
                    case 'satellite':
                      onMapType(MapType.hybrid);
                  }
                },
                itemBuilder: (_) => [
                  CheckedPopupMenuItem(
                    value: 'standard',
                    checked: mapType == MapType.normal,
                    child: Text(context.l10n.standard),
                  ),
                  CheckedPopupMenuItem(
                    value: 'satellite',
                    checked: mapType == MapType.hybrid ||
                        mapType == MapType.satellite,
                    child: Text(context.l10n.satellite),
                  ),
                ],
                child: const _MapFabChrome(icon: Icons.layers_outlined),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _MapFab extends StatelessWidget {
  const _MapFab({
    required this.icon,
    required this.tooltip,
    required this.onPressed,
  });

  final IconData icon;
  final String tooltip;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Semantics(
      button: true,
      label: tooltip,
      child: Tooltip(
        message: tooltip,
        child: Material(
          color: p.card,
          elevation: 3,
          shadowColor: Colors.black26,
          shape: const CircleBorder(),
          child: InkWell(
            customBorder: const CircleBorder(),
            onTap: onPressed,
            child: SizedBox(
              width: 44,
              height: 44,
              child: Icon(icon, size: 22, color: p.textPrimary),
            ),
          ),
        ),
      ),
    );
  }
}

class _MapFabChrome extends StatelessWidget {
  const _MapFabChrome({required this.icon});

  final IconData icon;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Material(
      color: p.card,
      elevation: 3,
      shadowColor: Colors.black26,
      shape: const CircleBorder(),
      child: SizedBox(
        width: 44,
        height: 44,
        child: Icon(icon, size: 22, color: p.textPrimary),
      ),
    );
  }
}
