import 'package:flutter/material.dart';

import '../../../../core/constants/app_theme.dart';

/// Fleet Alerts palette: the mockup colours (ChatGPT design boards) in light
/// mode, the app's own dark surfaces and status tones in dark mode.
@immutable
class FleetAlertsColors {
  const FleetAlertsColors._({
    required this.navy,
    required this.teal,
    required this.bg,
    required this.card,
    required this.secondary,
    required this.mutedFill,
    required this.pillFill,
    required this.critical,
    required this.warning,
    required this.info,
    required this.success,
    required this.criticalSoft,
    required this.warningSoft,
    required this.infoSoft,
    required this.chevron,
    required this.bone,
    required this.onStripe,
  });

  static FleetAlertsColors of(BuildContext context) =>
      context.sg.isDark ? dark : light;

  /// Fill behind white text (selected tab, retry button), same in both modes.
  static const tealFill = Color(0xFF0E4B52);

  static const light = FleetAlertsColors._(
    navy: Color(0xFF0A2E33),
    teal: Color(0xFF0E4B52),
    bg: Color(0xFFF0F7F6),
    card: Color(0xFFFFFFFF),
    secondary: Color(0xFF718096),
    mutedFill: Color(0xFFE8EEF2),
    pillFill: Color(0xFFF1F5F9),
    critical: Color(0xFFDC2626),
    warning: Color(0xFFF59E0B),
    info: Color(0xFF3B82F6),
    success: Color(0xFF16A34A),
    criticalSoft: Color(0xFFFEE2E2),
    warningSoft: Color(0xFFFEF3C7),
    infoSoft: Color(0xFFDBEAFE),
    chevron: Color(0xFFB8C4CE),
    bone: Color(0xFFE2E8F0),
    onStripe: Color(0xFFFFFFFF),
  );

  static const dark = FleetAlertsColors._(
    navy: Color(0xFFF0F7F6),
    teal: Color(0xFF26C6B2),
    bg: Color(0xFF081E22),
    card: Color(0xFF0C2A2F),
    secondary: Color(0xFF8DB5B8),
    mutedFill: Color(0xFF133035),
    pillFill: Color(0xFF133035),
    critical: Color(0xFFF87171),
    warning: Color(0xFFF59E0B),
    info: Color(0xFF60A5FA),
    success: Color(0xFF10B981),
    criticalSoft: Color(0xFF2D3438),
    warningSoft: Color(0xFF2D3A2A),
    infoSoft: Color(0xFF183B4B),
    chevron: Color(0xFF7FAAAD),
    bone: Color(0xFF1A3D42),
    onStripe: Color(0xFF0A2E33),
  );

  /// Headings and primary text.
  final Color navy;

  /// Accent for text, icons and outlines.
  final Color teal;
  final Color bg;
  final Color card;
  final Color secondary;

  /// Tab track and illustration shapes.
  final Color mutedFill;
  final Color pillFill;
  final Color critical;
  final Color warning;
  final Color info;
  final Color success;
  final Color criticalSoft;
  final Color warningSoft;
  final Color infoSoft;
  final Color chevron;

  /// Loading skeleton blocks.
  final Color bone;

  /// Icon on a filled severity circle.
  final Color onStripe;
}
