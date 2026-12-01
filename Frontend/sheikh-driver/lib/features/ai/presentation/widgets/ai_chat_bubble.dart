import 'package:flutter/material.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:intl/intl.dart';
import 'package:url_launcher/url_launcher.dart';
import '../../../../core/constants/app_theme.dart';
import '../../../fleet/domain/gps_freshness.dart';
import '../../../navigation/utils/external_maps.dart';
import '../../domain/ai_assistant_theme.dart';
import '../../domain/ai_chat_models.dart';
import '../../domain/ai_structured_payload.dart';
import '../ai_message_segments.dart';
import 'ai_robot_avatar.dart';
import 'ai_structured_cards.dart';

class AiChatBubbleTile extends StatelessWidget {
  const AiChatBubbleTile({
    super.key,
    required this.bubble,
    required this.maxWidth,
  });

  final AiChatBubble bubble;
  final double maxWidth;

  @override
  Widget build(BuildContext context) {
    final isUser = bubble.isUser;
    final structured = parseAiStructuredPayload(
      bubble.structuredPayload,
      toolUsed: bubble.toolUsed,
    );
    final showProse = structured?.fleetStatus == null ||
        bubble.content.trim().length > 120;

    return Padding(
      padding: const EdgeInsets.only(bottom: 12),
      child: Column(
        crossAxisAlignment:
            isUser ? CrossAxisAlignment.end : CrossAxisAlignment.start,
        children: [
          Row(
            mainAxisAlignment:
                isUser ? MainAxisAlignment.end : MainAxisAlignment.start,
            crossAxisAlignment: CrossAxisAlignment.end,
            children: [
              if (!isUser) ...[
                const AiRobotAvatar(size: 32, compact: true),
                const SizedBox(width: 8),
              ],
              Flexible(
                child: ConstrainedBox(
                  constraints: BoxConstraints(maxWidth: maxWidth),
                  child: _BubbleBody(bubble: bubble, showProse: showProse),
                ),
              ),
            ],
          ),
          if (!isUser && structured != null && structured.hasWidgets) ...[
            const SizedBox(height: 8),
            ConstrainedBox(
              constraints: BoxConstraints(maxWidth: maxWidth),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  if (structured.fleetStatus != null)
                    AiFleetSummaryCard(summary: structured.fleetStatus!),
                  for (final alert in structured.alerts) ...[
                    const SizedBox(height: 8),
                    AiAlertInsightCard(alert: alert),
                  ],
                ],
              ),
            ),
          ],
          if (!isUser)
            for (final card in bubble.cards) ...[
              const SizedBox(height: 8),
              ConstrainedBox(
                constraints: BoxConstraints(maxWidth: maxWidth),
                child: AiVehicleCardTile(card: card),
              ),
            ],
          if (isUser) ...[
            const SizedBox(height: 4),
            _UserMeta(createdAt: bubble.createdAt ?? DateTime.now()),
          ],
        ],
      ),
    );
  }
}

class _BubbleBody extends StatelessWidget {
  const _BubbleBody({required this.bubble, required this.showProse});

  final AiChatBubble bubble;
  final bool showProse;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final isUser = bubble.isUser;
    final fg = isUser ? Colors.white : p.textPrimary;
    final bg = isUser ? AiAssistantColors.userBubble : p.card;
    final segments = splitAiMessage(bubble.content);

    if (!showProse && !isUser && bubble.content.trim().isEmpty) {
      return const SizedBox.shrink();
    }

    return DecoratedBox(
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.only(
          topLeft: const Radius.circular(AppRadii.lg),
          topRight: const Radius.circular(AppRadii.lg),
          bottomLeft: Radius.circular(isUser ? AppRadii.lg : 6),
          bottomRight: Radius.circular(isUser ? 6 : AppRadii.lg),
        ),
        border: isUser
            ? null
            : Border.all(color: p.border.withValues(alpha: 0.75)),
        boxShadow: isUser ? null : AppShadows.card,
      ),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 11),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          mainAxisSize: MainAxisSize.min,
          children: [
            if (showProse)
              for (final seg in segments)
                if (seg.preformatted)
                  _PreformattedBlock(text: seg.text, color: fg)
                else
                  SelectableText(
                    seg.text,
                    style: TextStyle(
                      fontSize: 14,
                      height: 1.4,
                      fontWeight: FontWeight.w500,
                      color: fg,
                    ),
                  ),
          ],
        ),
      ),
    );
  }
}

class _UserMeta extends StatelessWidget {
  const _UserMeta({required this.createdAt});

  final DateTime createdAt;

  @override
  Widget build(BuildContext context) {
    final time = DateFormat('h:mm a').format(createdAt.toLocal());
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Text(
          time,
          style: TextStyle(fontSize: 11, color: context.sg.textMuted),
        ),
        const SizedBox(width: 4),
        Icon(
          Icons.done_all_rounded,
          size: 14,
          color: AiAssistantColors.heroBottom.withValues(alpha: 0.9),
        ),
      ],
    );
  }
}

class _PreformattedBlock extends StatelessWidget {
  const _PreformattedBlock({required this.text, required this.color});
  final String text;
  final Color color;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      margin: const EdgeInsets.symmetric(vertical: 4),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.06),
        borderRadius: BorderRadius.circular(6),
      ),
      child: SingleChildScrollView(
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsets.all(8),
        child: SelectableText(
          text,
          style: TextStyle(
            fontFamily: 'monospace',
            fontSize: 12.5,
            height: 1.35,
            color: color,
          ),
        ),
      ),
    );
  }
}


/// Vehicle card under an answer, to the same design as the ERP: a small map with the place and
/// "Open map", plate / model / status, location, speed, coordinates and last update, and the
/// assigned driver with a call button. The ERP's Track live / History / Assign trip buttons open
/// ERP pages, so the app does not show them.
class AiVehicleCardTile extends StatelessWidget {
  const AiVehicleCardTile({super.key, required this.card});

  final AiVehicleCard card;

  static const _border = Color(0xFFE3E6EA);
  static const _tile = Color(0xFFF3F4F6);
  static const _muted = Color(0xFF6B7280);
  static const _ink = Color(0xFF111827);
  static const _accentSoft = Color(0xFFDCE8FB);
  static const _accentInk = Color(0xFF1F4F9E);

  static Color statusColor(String status) {
    switch (status) {
      case 'Moving':
        return const Color(0xFF15803D);
      case 'Idle':
        return const Color(0xFFB45309);
      case 'Parked':
        return const Color(0xFF1D4ED8);
      case 'SOS':
        return const Color(0xFFB91C1C);
      default:
        return const Color(0xFF475569);
    }
  }

  @override
  Widget build(BuildContext context) {
    final color = statusColor(card.status);
    final theme = Theme.of(context);
    final updated = card.lastUpdateUtc;
    final fresh = card.freshness();
    final subtitle = card.subtitle;
    return Semantics(
      label: '${card.title}, ${card.status}',
      child: Container(
        clipBehavior: Clip.antiAlias,
        decoration: BoxDecoration(
          color: Colors.white,
          borderRadius: BorderRadius.circular(16),
          border: Border.all(color: _border),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            if (card.hasPosition)
              _MapPreview(card: card, pinColor: color)
            else
              Container(
                color: const Color(0xFFF6F7F9),
                padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
                child: Row(
                  children: [
                    const Icon(Icons.location_off_outlined, size: 16, color: _muted),
                    const SizedBox(width: 6),
                    Text('No position reported yet',
                        style: theme.textTheme.bodySmall?.copyWith(color: _muted)),
                  ],
                ),
              ),
            Padding(
              padding: const EdgeInsets.all(14),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Row(
                    children: [
                      Container(
                        width: 44,
                        height: 44,
                        decoration: BoxDecoration(
                          color: _tile,
                          borderRadius: BorderRadius.circular(10),
                        ),
                        child: const Icon(Icons.airport_shuttle_outlined, color: _ink),
                      ),
                      const SizedBox(width: 12),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              card.title,
                              style: theme.textTheme.titleMedium?.copyWith(
                                  fontWeight: FontWeight.w600, color: _ink),
                              overflow: TextOverflow.ellipsis,
                            ),
                            if (subtitle != null)
                              Text(
                                subtitle,
                                style: theme.textTheme.bodySmall?.copyWith(color: _muted),
                                overflow: TextOverflow.ellipsis,
                              ),
                          ],
                        ),
                      ),
                      Container(
                        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                        decoration: BoxDecoration(
                          color: color.withValues(alpha: 0.12),
                          borderRadius: BorderRadius.circular(999),
                        ),
                        child: Row(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Container(
                              width: 7,
                              height: 7,
                              decoration: BoxDecoration(color: color, shape: BoxShape.circle),
                            ),
                            const SizedBox(width: 6),
                            Text(
                              card.status,
                              style: theme.textTheme.labelSmall
                                  ?.copyWith(color: color, fontWeight: FontWeight.w600),
                            ),
                          ],
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 12),
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Expanded(child: _Fact(label: 'Location', value: card.place(1))),
                      const SizedBox(width: 8),
                      Expanded(child: _Fact(label: 'Speed', value: card.speedLabel)),
                    ],
                  ),
                  const SizedBox(height: 8),
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Expanded(
                        child: _Fact(
                            label: 'GPS coordinates',
                            value: card.coordinatesLabel,
                            small: true),
                      ),
                      const SizedBox(width: 8),
                      Expanded(
                        child: _Fact(
                          label: 'Last update',
                          value: updated == null
                              ? ''
                              : DateFormat.jm().format(updated.toLocal()),
                          note: updated != null && fresh != 'Live'
                              ? formatRelativeAge(updated.toLocal())
                              : null,
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 8),
                  _DriverRow(card: card),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _MapPreview extends StatelessWidget {
  const _MapPreview({required this.card, required this.pinColor});

  final AiVehicleCard card;
  final Color pinColor;

  @override
  Widget build(BuildContext context) {
    final at = LatLng(card.latitude!, card.longitude!);
    final place = card.place(2);
    final url = card.externalMapUrl;
    return SizedBox(
      height: 150,
      child: Stack(
        children: [
          Positioned.fill(
            child: IgnorePointer(
              child: GoogleMap(
                initialCameraPosition: CameraPosition(target: at, zoom: 15),
                liteModeEnabled: true,
                zoomControlsEnabled: false,
                myLocationButtonEnabled: false,
                mapToolbarEnabled: false,
                compassEnabled: false,
                scrollGesturesEnabled: false,
                zoomGesturesEnabled: false,
                rotateGesturesEnabled: false,
                tiltGesturesEnabled: false,
                markers: {
                  Marker(
                    markerId: MarkerId('v${card.vehicleId}'),
                    position: at,
                    icon: BitmapDescriptor.defaultMarkerWithHue(
                        HSVColor.fromColor(pinColor).hue),
                  ),
                },
              ),
            ),
          ),
          if (place.isNotEmpty)
            Positioned(
              left: 10,
              bottom: 10,
              right: 120,
              child: Align(
                alignment: Alignment.centerLeft,
                child: _MapChip(
                  icon: Icons.place_outlined,
                  label: place,
                ),
              ),
            ),
          if (url != null)
            Positioned(
              right: 10,
              bottom: 10,
              child: _MapChip(
                icon: Icons.open_in_new,
                label: 'Open map',
                accent: true,
                onTap: () => ExternalMapsLauncher.openUrl(url),
              ),
            ),
        ],
      ),
    );
  }
}

class _MapChip extends StatelessWidget {
  const _MapChip({required this.icon, required this.label, this.accent = false, this.onTap});

  final IconData icon;
  final String label;
  final bool accent;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final color = accent ? AiVehicleCardTile._accentInk : AiVehicleCardTile._ink;
    final chip = Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 7),
      decoration: BoxDecoration(
        color: Colors.white,
        borderRadius: BorderRadius.circular(10),
        border: Border.all(color: AiVehicleCardTile._border),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(icon, size: 16, color: AiVehicleCardTile._accentInk),
          const SizedBox(width: 6),
          Flexible(
            child: Text(
              label,
              overflow: TextOverflow.ellipsis,
              style: Theme.of(context).textTheme.bodySmall?.copyWith(
                  color: color, fontWeight: accent ? FontWeight.w500 : null),
            ),
          ),
        ],
      ),
    );
    if (onTap == null) return chip;
    return Material(
      color: Colors.transparent,
      child: InkWell(
        borderRadius: BorderRadius.circular(10),
        onTap: onTap,
        child: chip,
      ),
    );
  }
}

class _Fact extends StatelessWidget {
  const _Fact({required this.label, required this.value, this.small = false, this.note});

  final String label;
  final String value;
  final bool small;
  final String? note;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
      decoration: BoxDecoration(
        color: AiVehicleCardTile._tile,
        borderRadius: BorderRadius.circular(10),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(label,
              style: theme.textTheme.labelSmall?.copyWith(color: AiVehicleCardTile._muted)),
          const SizedBox(height: 3),
          Text(
            value.isEmpty ? '—' : value,
            style: (small ? theme.textTheme.bodySmall : theme.textTheme.titleSmall)?.copyWith(
              color: AiVehicleCardTile._ink,
              fontWeight: small ? FontWeight.w500 : FontWeight.w600,
            ),
          ),
          if (note != null)
            Text(note!,
                style: theme.textTheme.labelSmall?.copyWith(color: const Color(0xFFB45309))),
        ],
      ),
    );
  }
}

class _DriverRow extends StatelessWidget {
  const _DriverRow({required this.card});

  final AiVehicleCard card;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final name = card.driverName;
    final tel = card.telUri;
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
      decoration: BoxDecoration(
        color: AiVehicleCardTile._tile,
        borderRadius: BorderRadius.circular(10),
      ),
      child: Row(
        children: [
          CircleAvatar(
            radius: 20,
            backgroundColor:
                name == null ? const Color(0xFFE5E7EB) : AiVehicleCardTile._accentSoft,
            child: name == null
                ? const Icon(Icons.person_off_outlined, size: 20, color: AiVehicleCardTile._muted)
                : Text(card.driverInitials,
                    style: theme.textTheme.titleSmall?.copyWith(
                        color: AiVehicleCardTile._accentInk, fontWeight: FontWeight.w600)),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  name ?? 'No driver assigned',
                  overflow: TextOverflow.ellipsis,
                  style: theme.textTheme.titleSmall?.copyWith(
                      color: AiVehicleCardTile._ink, fontWeight: FontWeight.w600),
                ),
                if (name != null)
                  Text('Assigned driver',
                      style: theme.textTheme.bodySmall
                          ?.copyWith(color: AiVehicleCardTile._muted)),
              ],
            ),
          ),
          if (name != null && tel != null)
            IconButton(
              tooltip: 'Call $name',
              icon: const Icon(Icons.call_outlined, color: AiVehicleCardTile._accentInk),
              onPressed: () => launchUrl(tel),
            ),
        ],
      ),
    );
  }
}
