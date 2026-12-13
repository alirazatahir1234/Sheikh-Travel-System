import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/material.dart';

import '../../../../core/constants/app_theme.dart';
import '../../domain/fleet_models.dart';
import 'fleet_kpi_strip.dart';

/// The five indicator states from the Figma "Status Dot" component, plus SOS.
enum LiveDotState { online, moving, idle, sos, offline, noGps }

/// Online-but-not-moving states (parked, ACC unknown) read as plain "Online".
LiveDotState liveDotStateFor(FleetTrackStatus status) => switch (status) {
      FleetTrackStatus.moving => LiveDotState.moving,
      FleetTrackStatus.idle => LiveDotState.idle,
      FleetTrackStatus.parked => LiveDotState.online,
      FleetTrackStatus.unknown => LiveDotState.online,
      FleetTrackStatus.sos => LiveDotState.sos,
      FleetTrackStatus.offline => LiveDotState.offline,
      FleetTrackStatus.neverSeen => LiveDotState.noGps,
    };

const kLiveOnlineGreen = Color(0xFF16A34A);

Color liveDotColor(LiveDotState state) => switch (state) {
      LiveDotState.online => kLiveOnlineGreen,
      LiveDotState.moving => fleetStatusColor(FleetTrackStatus.moving),
      LiveDotState.idle => fleetStatusColor(FleetTrackStatus.idle),
      LiveDotState.sos => fleetStatusColor(FleetTrackStatus.sos),
      LiveDotState.offline => fleetStatusColor(FleetTrackStatus.offline),
      LiveDotState.noGps => fleetStatusColor(FleetTrackStatus.neverSeen),
    };

/// True for states that blink and pulse while the fix is fresh.
bool liveDotCanPulse(LiveDotState state) =>
    state != LiveDotState.offline && state != LiveDotState.noGps;

/// Live vehicle status indicator (Figma "Status Dot").
///
/// Live states (Online / Moving / Idle / SOS) blink the core dot
/// (100% → 40% opacity, 1.2 s loop) and send out radar rings that grow to
/// 1.6× and fade. Offline / No GPS are drawn steady. [pulse] = false draws a
/// live state steady too — used when the last fix is stale (SG-04), so an
/// old position never looks live. The phone's reduce-motion setting turns
/// the animation off and keeps the static rings.
class LiveStatusDot extends StatefulWidget {
  const LiveStatusDot({
    super.key,
    required this.state,
    this.pulse = true,
    this.size = 22,
    this.borderColor,
    this.semanticLabel,
  });

  final LiveDotState state;
  final bool pulse;

  /// Outer box; the core dot is ~40% of it, like the Figma component.
  final double size;

  /// Ring around the core dot; defaults to the card colour.
  final Color? borderColor;
  final String? semanticLabel;

  @override
  State<LiveStatusDot> createState() => _LiveStatusDotState();
}

class _LiveStatusDotState extends State<LiveStatusDot>
    with SingleTickerProviderStateMixin {
  AnimationController? _controller;

  bool _wantsAnimation(BuildContext context) =>
      widget.pulse &&
      liveDotCanPulse(widget.state) &&
      !(MediaQuery.maybeDisableAnimationsOf(context) ?? false);

  Duration get _period => widget.state == LiveDotState.sos
      ? const Duration(milliseconds: 700)
      : const Duration(milliseconds: 1200);

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _sync();
  }

  @override
  void didUpdateWidget(covariant LiveStatusDot oldWidget) {
    super.didUpdateWidget(oldWidget);
    _sync();
  }

  void _sync() {
    if (_wantsAnimation(context)) {
      final c = _controller ??= AnimationController(vsync: this);
      if (c.duration != _period) c.duration = _period;
      if (!c.isAnimating) unawaited(c.repeat());
    } else {
      _controller?.stop();
    }
  }

  @override
  void dispose() {
    _controller?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final color = liveDotColor(widget.state);
    final border = widget.borderColor ?? context.sg.card;
    final animate = _wantsAnimation(context) && _controller != null;
    final steadyRings = widget.pulse && liveDotCanPulse(widget.state);

    Widget paint(double t) => CustomPaint(
          size: Size.square(widget.size),
          painter: _DotPainter(
            color: color,
            border: border,
            t: t,
            animated: animate,
            rings: steadyRings,
          ),
        );

    return Semantics(
      label: widget.semanticLabel,
      child: SizedBox.square(
        dimension: widget.size,
        child: animate
            ? AnimatedBuilder(
                animation: _controller!,
                builder: (_, __) => paint(_controller!.value),
              )
            : paint(0),
      ),
    );
  }
}

class _DotPainter extends CustomPainter {
  _DotPainter({
    required this.color,
    required this.border,
    required this.t,
    required this.animated,
    required this.rings,
  });

  final Color color;
  final Color border;
  final double t;
  final bool animated;
  final bool rings;

  @override
  void paint(Canvas canvas, Size size) {
    final c = size.center(Offset.zero);
    final half = size.shortestSide / 2;
    final coreR = half * 0.41;

    if (rings && animated) {
      // Two rings half a cycle apart: each grows from the core to 1.6× the
      // static outer ring and fades out on the way.
      for (final phase in const [0.0, 0.5]) {
        final p = (t + phase) % 1.0;
        final r = coreR + (half * 1.6 - coreR) * p;
        canvas.drawCircle(
          c,
          r,
          Paint()..color = color.withValues(alpha: 0.30 * (1 - p)),
        );
      }
    } else if (rings) {
      // Reduce-motion: the Figma static look (outer 15%, inner 30%).
      canvas.drawCircle(
          c, half, Paint()..color = color.withValues(alpha: 0.15));
      canvas.drawCircle(
        c,
        half * 0.68,
        Paint()..color = color.withValues(alpha: 0.30),
      );
    }

    final coreAlpha =
        animated ? 0.4 + 0.6 * (0.5 + 0.5 * math.cos(2 * math.pi * t)) : 1.0;
    canvas.drawCircle(c, coreR + 2, Paint()..color = border);
    canvas.drawCircle(
      c,
      coreR,
      Paint()..color = color.withValues(alpha: coreAlpha),
    );
  }

  @override
  bool shouldRepaint(covariant _DotPainter old) =>
      old.t != t ||
      old.color != color ||
      old.border != border ||
      old.animated != animated ||
      old.rings != rings;
}
