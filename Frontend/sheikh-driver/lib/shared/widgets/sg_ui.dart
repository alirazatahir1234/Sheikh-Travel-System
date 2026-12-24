import 'dart:async';
export 'sg_brand_loader.dart';

import 'package:flutter/material.dart';
import '../../core/constants/app_theme.dart';
import '../../core/errors/error_handler.dart';
import '../../core/l10n/l10n.dart';
import '../../core/l10n/ui_text.dart';

class SgCard extends StatelessWidget {
  const SgCard({
    super.key,
    required this.child,
    this.padding = const EdgeInsets.all(AppSpacing.lg),
    this.onTap,
    this.margin,
    this.elevated = true,
  });

  final Widget child;
  final EdgeInsetsGeometry padding;
  final VoidCallback? onTap;
  final EdgeInsetsGeometry? margin;
  final bool elevated;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final body = Container(
      margin: margin,
      decoration: BoxDecoration(
        color: p.card,
        borderRadius: BorderRadius.circular(AppRadii.lg),
        border: Border.all(color: p.border.withValues(alpha: 0.72)),
        boxShadow: elevated ? AppShadows.card : null,
      ),
      child: Material(
        color: Colors.transparent,
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(AppRadii.lg),
          child: Padding(padding: padding, child: child),
        ),
      ),
    );
    return body;
  }
}

class StatusBadge extends StatelessWidget {
  const StatusBadge(
    this.label, {
    super.key,
    this.color,
    this.radius = AppRadii.pill,
  });

  final String label;
  final Color? color;

  /// Defaults to pill; use [AppRadii.md] on cards for radius consistency.
  final double radius;

  @override
  Widget build(BuildContext context) {
    // Colour comes from the English API value; the text is translated.
    final c = context.sg.ink(color ?? AppColors.statusColor(label));
    final shown = trUi(context.l10n, label);
    // The bright status colour on the 12% tint failed WCAG in light mode
    // (cyan 1.7:1, amber 2.0:1, green 2.3:1). Darken the text on the light
    // tint; on the dark tint the bright colour already has enough contrast.
    final textColor =
        Theme.of(context).brightness == Brightness.dark ? c : readableOnTint(c);
    // State is shown by colour too; screen readers get it as words.
    return Semantics(
      label: context.l10n.status3(shown),
      excludeSemantics: true,
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
        decoration: BoxDecoration(
          color: c.withValues(alpha: 0.12),
          borderRadius: BorderRadius.circular(radius),
          border: Border.all(color: c.withValues(alpha: 0.22)),
        ),
        child: Text(
          shown,
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
          style: TextStyle(
            color: textColor,
            fontSize: 11,
            fontWeight: FontWeight.w700,
            letterSpacing: 0.15,
          ),
        ),
      ),
    );
  }

  /// A darker shade of [c] (≈ the 700/800 tone) that reaches readable contrast
  /// on the light status tint while keeping the hue recognisable.
  @visibleForTesting
  static Color readableOnTint(Color c) {
    final hsl = HSLColor.fromColor(c);
    return hsl.withLightness(hsl.lightness.clamp(0.0, 0.32)).toColor();
  }
}

/// Spoken text for an unread badge (TalkBack / VoiceOver).
String unreadSemanticsLabel(int unread) => unread > 99
    ? L10n.current.moreThan99UnreadNotifications
    : '$unread unread notifications';

/// Initials avatar used on driver list / detail / assignment pickers.
class SgAvatar extends StatelessWidget {
  const SgAvatar({
    super.key,
    required this.label,
    this.size = 44,
    this.color,
  });

  final String label;
  final double size;
  final Color? color;

  @override
  Widget build(BuildContext context) {
    final c = context.sg.ink(color ?? context.sg.brand);
    final trimmed = label.trim();
    final initial = trimmed.isEmpty
        ? '?'
        : String.fromCharCode(trimmed.runes.first).toUpperCase();
    return Container(
      width: size,
      height: size,
      alignment: Alignment.center,
      decoration: BoxDecoration(
        color: c.withValues(alpha: 0.12),
        borderRadius: BorderRadius.circular(size * 0.28),
        border: Border.all(color: c.withValues(alpha: 0.18)),
      ),
      child: Text(
        initial,
        style: TextStyle(
          color: c,
          fontWeight: FontWeight.w800,
          fontSize: size * 0.38,
          height: 1,
        ),
      ),
    );
  }
}

/// Key / value row for detail cards (license, assignment, profile).
class SgDetailRow extends StatelessWidget {
  const SgDetailRow(
    this.label,
    this.value, {
    super.key,
    this.valueColor,
    this.showDivider = false,
  });

  final String label;
  final String value;
  final Color? valueColor;
  final bool showDivider;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 8),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              SizedBox(
                width: 118,
                child: Text(
                  label,
                  style: TextStyle(
                    fontSize: 13,
                    height: 1.3,
                    color: p.textMuted,
                    fontWeight: FontWeight.w500,
                  ),
                ),
              ),
              Expanded(
                child: Text(
                  value,
                  style: TextStyle(
                    fontSize: 13,
                    height: 1.3,
                    fontWeight: FontWeight.w600,
                    color: valueColor ?? p.textPrimary,
                  ),
                ),
              ),
            ],
          ),
        ),
        if (showDivider) Divider(height: 1, color: p.divider),
      ],
    );
  }
}

/// Compact metric cell for horizontal stats strips (drivers hub, etc.).
class SgMetricPill extends StatelessWidget {
  const SgMetricPill({
    super.key,
    required this.label,
    required this.value,
    this.accent,
  });

  final String label;
  final String value;
  final Color? accent;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final c = p.ink(accent ?? p.brand);
    return Container(
      constraints: const BoxConstraints(minWidth: 72),
      padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
      decoration: BoxDecoration(
        color: p.card,
        borderRadius: BorderRadius.circular(AppRadii.md),
        border: Border.all(color: p.border.withValues(alpha: 0.75)),
      ),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            value,
            style: TextStyle(
              fontSize: 18,
              fontWeight: FontWeight.w800,
              letterSpacing: -0.3,
              color: c,
              height: 1.1,
            ),
          ),
          const SizedBox(height: 2),
          Text(
            label,
            style: TextStyle(
              fontSize: 11,
              fontWeight: FontWeight.w500,
              color: p.textMuted,
            ),
          ),
        ],
      ),
    );
  }
}

class SgSectionTitle extends StatelessWidget {
  const SgSectionTitle(this.title, {super.key, this.action, this.subtitle});
  final String title;
  final String? subtitle;
  final Widget? action;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                title,
                style: Theme.of(context).textTheme.titleMedium?.copyWith(
                      color: p.textPrimary,
                      fontWeight: FontWeight.w700,
                      letterSpacing: -0.2,
                    ),
              ),
              if (subtitle != null) ...[
                const SizedBox(height: 2),
                Text(
                  subtitle!,
                  style: Theme.of(context).textTheme.bodySmall?.copyWith(
                        color: p.textMuted,
                        fontSize: 12,
                      ),
                ),
              ],
            ],
          ),
        ),
        if (action != null) action!,
      ],
    );
  }
}

class SgPrimaryButton extends StatelessWidget {
  const SgPrimaryButton({
    super.key,
    required this.label,
    required this.onPressed,
    this.loading = false,
    this.icon,
  });

  final String label;
  final VoidCallback? onPressed;
  final bool loading;
  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    return FilledButton(
      onPressed: loading ? null : onPressed,
      child: loading
          ? const SizedBox(
              height: 22,
              width: 22,
              child: CircularProgressIndicator(
                  strokeWidth: 2.4, color: Colors.white),
            )
          : icon == null
              ? Text(label)
              : Row(
                  mainAxisAlignment: MainAxisAlignment.center,
                  children: [
                    Icon(icon, size: 20),
                    const SizedBox(width: 8),
                    Text(label),
                  ],
                ),
    );
  }
}

class SgDangerOutlineButton extends StatelessWidget {
  const SgDangerOutlineButton({
    super.key,
    required this.label,
    required this.onPressed,
  });

  final String label;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    return OutlinedButton(
      onPressed: onPressed,
      style: OutlinedButton.styleFrom(
        foregroundColor: context.sg.danger,
        side: BorderSide(
            color: context.sg.danger.withValues(alpha: 0.55), width: 1.4),
      ),
      child: Text(label),
    );
  }
}

/// Animated shimmer placeholder for lists and dashboards.
class SgSkeleton extends StatefulWidget {
  const SgSkeleton({
    super.key,
    this.height = 16,
    this.width,
    this.radius = AppRadii.sm,
  });

  final double height;
  final double? width;
  final double radius;

  @override
  State<SgSkeleton> createState() => _SgSkeletonState();
}

class _SgSkeletonState extends State<SgSkeleton>
    with SingleTickerProviderStateMixin {
  late final AnimationController _ctrl;

  @override
  void initState() {
    super.initState();
    _ctrl = AnimationController(
      vsync: this,
      duration: const Duration(milliseconds: 1200),
    );
    unawaited(_ctrl.repeat());
  }

  @override
  void dispose() {
    _ctrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final base = context.sg.border.withValues(alpha: 0.45);
    final highlight = context.sg.card;
    return AnimatedBuilder(
      animation: _ctrl,
      builder: (context, _) {
        return Container(
          height: widget.height,
          width: widget.width,
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(widget.radius),
            gradient: LinearGradient(
              begin: Alignment(-1.2 + _ctrl.value * 2.4, 0),
              end: Alignment(-0.2 + _ctrl.value * 2.4, 0),
              colors: [base, highlight, base],
            ),
          ),
        );
      },
    );
  }
}

/// Modern empty state used across trips / fleet / inbox.
class SgEmptyState extends StatelessWidget {
  const SgEmptyState({
    super.key,
    required this.icon,
    required this.title,
    this.subtitle,
    this.actionLabel,
    this.onAction,
  });

  final IconData icon;
  final String title;
  final String? subtitle;
  final String? actionLabel;
  final VoidCallback? onAction;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.xxl),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Container(
              width: 72,
              height: 72,
              decoration: BoxDecoration(
                color: context.sg.brand.withValues(alpha: 0.10),
                borderRadius: BorderRadius.circular(AppRadii.xl),
              ),
              child: Icon(icon, size: 32, color: context.sg.brand),
            ),
            const SizedBox(height: AppSpacing.lg),
            Text(
              title,
              textAlign: TextAlign.center,
              style: Theme.of(context).textTheme.titleMedium?.copyWith(
                    color: p.textPrimary,
                    fontWeight: FontWeight.w700,
                  ),
            ),
            if (subtitle != null) ...[
              const SizedBox(height: AppSpacing.sm),
              Text(
                subtitle!,
                textAlign: TextAlign.center,
                style: Theme.of(context).textTheme.bodyMedium?.copyWith(
                      color: p.textSecondary,
                    ),
              ),
            ],
            if (actionLabel != null && onAction != null) ...[
              const SizedBox(height: AppSpacing.xl),
              SgPrimaryButton(label: actionLabel!, onPressed: onAction),
            ],
          ],
        ),
      ),
    );
  }
}

class SgErrorView extends StatelessWidget {
  const SgErrorView({
    super.key,
    required this.message,
    this.onRetry,
  });

  final String message;
  final VoidCallback? onRetry;

  @override
  Widget build(BuildContext context) {
    final cleaned = message.replaceFirst(RegExp(r'^Exception:\s*'), '').trim();
    final safeMessage = cleaned.toLowerCase().contains('dioexception')
        ? context.l10n.couldNotCompleteRequestPleaseCheck
        : (cleaned.isEmpty ? context.l10n.pleaseTryAgain : cleaned);
    final kind = ErrorHandler.classifyMessage(safeMessage);
    final (icon, title) = switch (kind) {
      ApiErrorKind.unauthorized => (
          Icons.lock_clock_outlined,
          context.l10n.sessionExpired,
        ),
      ApiErrorKind.forbidden => (
          Icons.lock_outline_rounded,
          context.l10n.accessRestricted2,
        ),
      _ => (
          Icons.cloud_off_rounded,
          context.l10n.somethingWentWrong,
        ),
    };
    return SgEmptyState(
      icon: icon,
      title: title,
      subtitle: safeMessage,
      actionLabel: onRetry == null ? null : context.l10n.tryAgain,
      onAction: onRetry,
    );
  }
}

/// Safe notification bell icon using [Stack] + [Opacity] instead of Material
/// [Badge] (which can trigger parentDataDirty semantics assertions mid-frame).
class SgNotificationBellIcon extends StatelessWidget {
  const SgNotificationBellIcon({
    super.key,
    required this.unreadCount,
    this.iconColor,
    this.icon = Icons.notifications_none_rounded,
  });

  final int unreadCount;
  final Color? iconColor;
  final IconData icon;

  @override
  Widget build(BuildContext context) {
    final showBadge = unreadCount > 0;
    final isOverflow = unreadCount > 99;
    // The Semantics node is always present (only its label changes), so
    // toggling the badge does not dirty the semantics tree mid-frame.
    return Semantics(
      label: showBadge ? unreadSemanticsLabel(unreadCount) : null,
      child: SizedBox(
        width: 28,
        height: 28,
        child: Stack(
          clipBehavior: Clip.none,
          alignment: Alignment.center,
          children: [
            Icon(icon, color: iconColor),
            Positioned(
              right: -4,
              top: -4,
              child: ExcludeSemantics(
                  child: IgnorePointer(
                child: Opacity(
                  opacity: showBadge ? 1 : 0,
                  child: Container(
                    constraints: BoxConstraints(
                      minWidth: isOverflow ? 20 : 15,
                    ),
                    padding: EdgeInsets.symmetric(
                      horizontal: isOverflow ? 3 : 4,
                      vertical: 1,
                    ),
                    decoration: BoxDecoration(
                      color: AppColors.error,
                      borderRadius: BorderRadius.circular(8),
                    ),
                    child: Text(
                      isOverflow ? '99+' : '$unreadCount',
                      textAlign: TextAlign.center,
                      style: TextStyle(
                        color: Colors.white,
                        fontSize: isOverflow ? 8.5 : 9.5,
                        fontWeight: FontWeight.w700,
                        height: 1.2,
                      ),
                    ),
                  ),
                ),
              )),
            ),
          ],
        ),
      ),
    );
  }
}

/// Sticky bottom action bar (Uber/Careem-style primary CTA).
class SgStickyActionBar extends StatelessWidget {
  const SgStickyActionBar({
    super.key,
    required this.child,
  });

  final Widget child;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Material(
      color: p.card,
      elevation: 12,
      shadowColor: Colors.black.withValues(alpha: 0.12),
      child: SafeArea(
        top: false,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(
            AppSpacing.lg,
            AppSpacing.md,
            AppSpacing.lg,
            AppSpacing.md,
          ),
          child: child,
        ),
      ),
    );
  }
}

/// Icon well used in list rows and dashboard cards.
class SgIconWell extends StatelessWidget {
  const SgIconWell({
    super.key,
    required this.icon,
    this.color,
    this.size = 40,
  });

  final IconData icon;
  final Color? color;
  final double size;

  @override
  Widget build(BuildContext context) {
    final c = context.sg.ink(color ?? context.sg.brand);
    return Container(
      width: size,
      height: size,
      decoration: BoxDecoration(
        color: c.withValues(alpha: 0.10),
        borderRadius: BorderRadius.circular(size * 0.3),
      ),
      child: Icon(icon, size: size * 0.48, color: c),
    );
  }
}

/// Inline empty hint inside a card (not a full-screen empty state).
class SgInlineEmpty extends StatelessWidget {
  const SgInlineEmpty({
    super.key,
    required this.message,
    this.icon,
  });

  final String message;
  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: AppSpacing.md),
      child: Row(
        children: [
          Icon(
            icon ?? Icons.info_outline_rounded,
            size: 18,
            color: p.textMuted,
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Text(
              message,
              style: TextStyle(
                fontSize: 13,
                height: 1.35,
                color: p.textSecondary,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
