import 'package:flutter/material.dart';
import '../../../core/constants/app_theme.dart';

/// AI Assistant visual tokens (mock parity; respects light/dark via [SgPalette]).
abstract class AiAssistantColors {
  static const heroTop = Color(0xFF0A2E33);
  static const heroBottom = Color(0xFF0E4B52);
  static const userBubble = Color(0xFF0A3A40);
  static const aiBubbleLight = Color(0xFFF1F5F9);
  static const critical = Color(0xFFDC2626);
  static const idle = Color(0xFFF59E0B);
  static const moving = Color(0xFF0EA5E9);
  static const online = Color(0xFF10B981);

  static LinearGradient heroGradient(BuildContext context) {
    final dark = Theme.of(context).brightness == Brightness.dark;
    if (dark) {
      return const LinearGradient(
        begin: Alignment.topLeft,
        end: Alignment.bottomRight,
        colors: [Color(0xFF0A3D36), Color(0xFF145E54)],
      );
    }
    return const LinearGradient(
      begin: Alignment.topLeft,
      end: Alignment.bottomRight,
      colors: [heroTop, heroBottom],
    );
  }
}

/// SheikhGo AI assistant surface tokens. Same visual language as the ERP dock
/// (white surface, teal actions, violet AI mark), with a dark variant.
class AiUi {
  const AiUi._(this.dark);

  factory AiUi.of(BuildContext context) =>
      AiUi._(Theme.of(context).brightness == Brightness.dark);

  final bool dark;

  static const violet = Color(0xFF5B3DB5);
  static const mint = Color(0xFF5EEAD4);
  static const teal = Color(0xFF17735F);

  Color get surface => dark ? const Color(0xFF081E22) : Colors.white;
  Color get card => dark ? const Color(0xFF0C2A2F) : Colors.white;
  Color get ink => dark ? const Color(0xFFF0F7F6) : const Color(0xFF14201E);
  Color get muted => dark ? const Color(0xFF8DB5B8) : const Color(0xFF56655F);
  Color get line => dark ? const Color(0xFF1A3D42) : const Color(0xFFE2E7E5);
  Color get lineSoft =>
      dark ? const Color(0xFF153538) : const Color(0xFFEEF1F0);
  Color get controlLine =>
      dark ? const Color(0xFF2A5258) : const Color(0xFFD5DCD9);
  Color get userBubble =>
      dark ? const Color(0xFF133035) : const Color(0xFFF1F4F2);
  Color get pill => dark ? const Color(0xFF0C2A2F) : const Color(0xFFF7F8F7);
  Color get track => dark ? const Color(0xFF1A3D42) : const Color(0xFFEEF1F0);
  Color get accent => dark ? const Color(0xFF26C6B2) : teal;
  Color get accentText =>
      dark ? const Color(0xFF5EEAD4) : const Color(0xFF0F5546);
  Color get accentSoft =>
      dark ? const Color(0xFF0F3A36) : const Color(0xFFF2FAF7);
  Color get accentLine =>
      dark ? const Color(0xFF1F5A52) : const Color(0xFFCFE7DF);
  Color get violetText => dark ? const Color(0xFFC9B8FF) : violet;
  Color get violetSoft =>
      dark ? const Color(0xFF2A2150) : const Color(0xFFEDE7FB);
  Color get violetLine =>
      dark ? const Color(0xFF4A3A8C) : const Color(0xFFD9CFF5);
  Color get planHead =>
      dark ? const Color(0xFF1B1836) : const Color(0xFFFAF8FF);
}
