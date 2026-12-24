import 'package:flutter/material.dart';

import '../../core/constants/app_theme.dart';
import '../../core/l10n/l10n.dart';
import '../../features/fleet/presentation/widgets/vehicle_comms_buttons.dart';
import 'sg_ui.dart';

/// Building parts of the owner screens (Home, Vehicles, Alerts, Drivers,
/// Menu). Rule for every part: text wraps and boxes grow with it. No fixed
/// heights, no "…", so nothing is cut on a 320 dp phone with large text.

/// Meaning of a colour on the owner screens.
enum OwnerTone { hot, danger, warn, good, quiet }

/// Ink on well for a [OwnerTone], readable in light and dark mode.
({Color ink, Color well}) ownerToneColors(BuildContext context, OwnerTone t) {
  final dark = Theme.of(context).brightness == Brightness.dark;
  return switch (t) {
    OwnerTone.hot => (ink: Colors.white, well: const Color(0xFFC62828)),
    OwnerTone.danger => dark
        ? (ink: const Color(0xFFFFB4AB), well: const Color(0xFF5A1F1F))
        : (ink: const Color(0xFFB42323), well: const Color(0xFFFBE3E3)),
    OwnerTone.warn => dark
        ? (ink: const Color(0xFFFFD08A), well: const Color(0xFF4A3310))
        : (ink: const Color(0xFF8A4B00), well: const Color(0xFFFCEBCF)),
    OwnerTone.good => dark
        ? (ink: const Color(0xFF7FE3D4), well: const Color(0xFF123F42))
        : (ink: const Color(0xFF0E4B52), well: const Color(0xFFCFF3EC)),
    OwnerTone.quiet => dark
        ? (ink: const Color(0xFFA9C7C9), well: const Color(0xFF1B3A3F))
        : (ink: const Color(0xFF3B5A5D), well: const Color(0xFFE3EBEB)),
  };
}

/// Ink for coloured words that sit on a card (no well behind them).
Color ownerToneText(BuildContext context, OwnerTone t) => ownerToneColors(
      context,
      t == OwnerTone.hot ? OwnerTone.danger : t,
    ).ink;

/// Brand colour for links and plain buttons.
Color ownerLink(BuildContext context) =>
    ownerToneColors(context, OwnerTone.good).ink;

/// True on very small phones, or when large text leaves little room. Screens
/// then drop decoration (map on Home, big titles) and close up gaps.
bool ownerTight(BuildContext context) {
  MediaQuery.sizeOf(context); // rebuild when the window changes
  // From the view, not MediaQuery: the shell has already taken the bottom
  // inset out of MediaQuery for its body, which would hide 48 dp.
  final v = View.of(context);
  final height =
      (v.physicalSize.height - v.viewPadding.top - v.viewPadding.bottom) /
          v.devicePixelRatio;
  return height < 420 + MediaQuery.textScalerOf(context).scale(16) * 9;
}

abstract final class OwnerText {
  static TextStyle title(BuildContext c) => _s(c, 26, FontWeight.w800, 1.25)
      .copyWith(letterSpacing: _latin(c) ? -0.5 : 0);
  static TextStyle hero(BuildContext c) => _s(c, 28, FontWeight.w800, 1.2)
      .copyWith(letterSpacing: _latin(c) ? -0.6 : 0);
  static TextStyle head(BuildContext c) => _s(c, 17, FontWeight.w700, 1.35);
  static TextStyle body(BuildContext c) => _s(c, 16, FontWeight.w600, 1.4);
  static TextStyle state(BuildContext c) => _s(c, 15, FontWeight.w700, 1.45);
  static TextStyle sub(BuildContext c) =>
      _s(c, 14, FontWeight.w500, 1.45).copyWith(color: c.sg.textSecondary);
  static TextStyle button(BuildContext c) => _s(c, 15, FontWeight.w700, 1.3);

  /// Tight letter spacing breaks joined Urdu and Arabic letters.
  static bool _latin(BuildContext c) =>
      Localizations.maybeLocaleOf(c)?.languageCode == 'en';

  static TextStyle _s(BuildContext c, double size, FontWeight w, double h) =>
      TextStyle(
        fontFamily: 'PlusJakartaSans',
        fontSize: size,
        fontWeight: w,
        height: h,
        letterSpacing: 0,
        color: c.sg.textPrimary,
      );
}

/// Page frame: safe areas, one scroll area, optional fixed [bottom].
class OwnerPage extends StatelessWidget {
  const OwnerPage({
    super.key,
    this.children = const [],
    this.slivers,
    this.onRefresh,
    this.bottom,
    this.controller,
  });

  /// Page content. The gap between children is 12 (8 on tight phones).
  final List<Widget> children;

  /// For long lists; used instead of [children]. Bring your own padding with
  /// [ownerPadding].
  final List<Widget>? slivers;
  final Future<void> Function()? onRefresh;
  final Widget? bottom;
  final ScrollController? controller;

  static EdgeInsets ownerPadding(BuildContext context) =>
      EdgeInsets.fromLTRB(16, ownerTight(context) ? 12 : 16, 16, 20);

  static double gap(BuildContext context) => ownerTight(context) ? 8 : 12;

  @override
  Widget build(BuildContext context) {
    final g = gap(context);
    Widget list = CustomScrollView(
      controller: controller,
      physics: const AlwaysScrollableScrollPhysics(),
      keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
      slivers: slivers ??
          [
            SliverPadding(
              padding: ownerPadding(context),
              sliver: SliverList.separated(
                itemCount: children.length,
                separatorBuilder: (_, __) => SizedBox(height: g),
                itemBuilder: (_, i) => children[i],
              ),
            ),
          ],
    );
    if (onRefresh != null) {
      list = RefreshIndicator(onRefresh: onRefresh!, child: list);
    }
    return Scaffold(
      backgroundColor: context.sg.surface,
      body: SafeArea(
        child: Column(
          children: [
            Expanded(child: list),
            if (bottom != null)
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
                child: bottom,
              ),
          ],
        ),
      ),
    );
  }
}

/// Title with buttons beside it; the buttons drop below when there is no room.
class OwnerTitleRow extends StatelessWidget {
  const OwnerTitleRow({
    super.key,
    required this.title,
    this.actions = const [],
    this.onBack,
  });

  final String title;
  final List<Widget> actions;
  final VoidCallback? onBack;

  @override
  Widget build(BuildContext context) {
    final text = Semantics(
      header: true,
      child: Text(title, style: OwnerText.title(context)),
    );
    return Wrap(
      alignment: WrapAlignment.spaceBetween,
      crossAxisAlignment: WrapCrossAlignment.center,
      spacing: 8,
      runSpacing: 8,
      children: [
        if (onBack == null)
          text
        else
          Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              OwnerRoundButton(
                icon: Icons.arrow_back_rounded,
                label: context.l10n.owBack,
                onPressed: onBack!,
              ),
              const SizedBox(width: 10),
              Flexible(child: text),
            ],
          ),
        if (actions.isNotEmpty)
          Wrap(spacing: 8, runSpacing: 8, children: actions),
      ],
    );
  }
}

/// White card.
class OwnerCard extends StatelessWidget {
  const OwnerCard({
    super.key,
    required this.child,
    this.padding = const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
    this.onTap,
  });

  final Widget child;
  final EdgeInsets padding;
  final VoidCallback? onTap;

  static const _radius = BorderRadius.all(Radius.circular(20));

  @override
  Widget build(BuildContext context) {
    return DecoratedBox(
      decoration: const BoxDecoration(
        borderRadius: _radius,
        boxShadow: [
          BoxShadow(
            color: Color(0x0F0A2E33),
            blurRadius: 12,
            offset: Offset(0, 2),
          ),
        ],
      ),
      child: Material(
        color: context.sg.card,
        borderRadius: _radius,
        clipBehavior: Clip.antiAlias,
        child: onTap == null
            ? Padding(padding: padding, child: child)
            : InkWell(
                onTap: onTap,
                child: Padding(padding: padding, child: child),
              ),
      ),
    );
  }
}

/// Small coloured square with an icon.
class OwnerWell extends StatelessWidget {
  const OwnerWell({super.key, required this.icon, required this.tone});

  final IconData icon;
  final OwnerTone tone;

  @override
  Widget build(BuildContext context) {
    final c = ownerToneColors(context, tone);
    return ExcludeSemantics(
      child: Container(
        width: 42,
        height: 42,
        decoration: BoxDecoration(
          color: c.well,
          borderRadius: BorderRadius.circular(14),
        ),
        child: Icon(icon, size: 22, color: c.ink),
      ),
    );
  }
}

/// Icon, name and an optional value on one tappable row, for menus and facts.
class OwnerRow extends StatelessWidget {
  const OwnerRow({
    super.key,
    required this.title,
    this.sub,
    this.value,
    this.valueTone,
    this.icon,
    this.leading,
    this.onTap,
    this.last = false,
  });

  final String title;
  final String? sub;
  final String? value;
  final OwnerTone? valueTone;
  final IconData? icon;
  final Widget? leading;
  final VoidCallback? onTap;

  /// No line below the last row of a card.
  final bool last;

  @override
  Widget build(BuildContext context) {
    final lead = leading ??
        (icon == null ? null : Icon(icon, size: 22, color: ownerLink(context)));
    final row = Container(
      constraints: const BoxConstraints(minHeight: 52),
      padding: const EdgeInsets.symmetric(vertical: 8),
      decoration: last
          ? null
          : BoxDecoration(
              border: Border(bottom: BorderSide(color: context.sg.divider)),
            ),
      child: Row(
        children: [
          if (lead != null) ...[lead, const SizedBox(width: 14)],
          Expanded(
            child: Wrap(
              alignment: WrapAlignment.spaceBetween,
              crossAxisAlignment: WrapCrossAlignment.center,
              spacing: 12,
              children: [
                Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Text(title, style: OwnerText.body(context)),
                    if (sub != null && sub!.isNotEmpty)
                      Text(sub!, style: OwnerText.sub(context)),
                  ],
                ),
                if (value != null)
                  Text(
                    value!,
                    style: OwnerText.state(context).copyWith(
                      color: valueTone == null
                          ? context.sg.textSecondary
                          : ownerToneText(context, valueTone!),
                    ),
                  ),
              ],
            ),
          ),
        ],
      ),
    );
    if (onTap == null) return row;
    return Semantics(
      button: true,
      child: InkWell(onTap: onTap, child: row),
    );
  }
}

/// Card with a small heading and rows ([OwnerRow]).
class OwnerSection extends StatelessWidget {
  const OwnerSection({super.key, this.title, required this.children});

  final String? title;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    return OwnerCard(
      padding: EdgeInsets.fromLTRB(14, title == null ? 2 : 12, 14, 2),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          if (title != null)
            Semantics(
              header: true,
              child: Text(
                title!,
                style: OwnerText.sub(context)
                    .copyWith(fontWeight: FontWeight.w700),
              ),
            ),
          ...children,
        ],
      ),
    );
  }
}

enum OwnerButtonKind { filled, soft, outline, danger, white }

/// Button whose text wraps instead of being cut.
class OwnerButton extends StatelessWidget {
  const OwnerButton({
    super.key,
    required this.label,
    required this.onPressed,
    this.kind = OwnerButtonKind.filled,
    this.icon,
    this.big = false,
    this.busy = false,
  });

  final String label;
  final VoidCallback? onPressed;
  final OwnerButtonKind kind;
  final IconData? icon;

  /// 56 dp high with larger text, for the main buttons of a page.
  final bool big;
  final bool busy;

  static TextStyle style(BuildContext context, {bool big = false}) => big
      ? OwnerText.head(context)
          .copyWith(fontWeight: FontWeight.w800, height: 1.25)
      : OwnerText.button(context);

  static double sidePadding(bool big) => big ? 14 : 16;

  @override
  Widget build(BuildContext context) {
    final dark = Theme.of(context).brightness == Brightness.dark;
    final link = ownerLink(context);
    final (Color bg, Color fg, BorderSide side) = switch (kind) {
      OwnerButtonKind.filled => dark
          ? (AppColors.emerald, const Color(0xFF062A2E), BorderSide.none)
          : (AppColors.primary, Colors.white, BorderSide.none),
      OwnerButtonKind.danger => (
          const Color(0xFFC62828),
          Colors.white,
          BorderSide.none,
        ),
      OwnerButtonKind.soft => (
          context.sg.chipBg,
          context.sg.textPrimary,
          BorderSide.none,
        ),
      OwnerButtonKind.outline => (
          context.sg.card,
          link,
          BorderSide(
            color: dark ? const Color(0xFF3A6166) : const Color(0xFFB7CFD0),
            width: 1.5,
          ),
        ),
      OwnerButtonKind.white => (
          context.sg.card,
          link,
          BorderSide(color: context.sg.border),
        ),
    };
    final off = onPressed == null || busy;
    final radius = BorderRadius.circular(
      kind == OwnerButtonKind.white ? 24 : (big ? 18 : 14),
    );
    return Semantics(
      button: true,
      enabled: !off,
      child: Opacity(
        opacity: off && !busy ? 0.5 : 1,
        child: Material(
          color: bg,
          shape: RoundedRectangleBorder(borderRadius: radius, side: side),
          clipBehavior: Clip.antiAlias,
          child: InkWell(
            onTap: off ? null : onPressed,
            child: Container(
              constraints: BoxConstraints(minHeight: big ? 56 : 48),
              padding: EdgeInsets.symmetric(
                horizontal: sidePadding(big),
                vertical: 8,
              ),
              child: Row(
                mainAxisSize: MainAxisSize.min,
                mainAxisAlignment: MainAxisAlignment.center,
                children: [
                  if (busy) ...[
                    SizedBox(
                      width: 18,
                      height: 18,
                      child: CircularProgressIndicator(
                        strokeWidth: 2.4,
                        color: fg,
                      ),
                    ),
                    const SizedBox(width: 8),
                  ] else if (icon != null) ...[
                    Icon(icon, size: 20, color: fg),
                    const SizedBox(width: 8),
                  ],
                  Flexible(
                    child: Text(
                      label,
                      textAlign: TextAlign.center,
                      style: style(context, big: big).copyWith(color: fg),
                    ),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// Buttons side by side at equal width when every label fits, else stacked.
class OwnerButtonBar extends StatelessWidget {
  const OwnerButtonBar({super.key, required this.buttons});

  final List<OwnerButton> buttons;

  @override
  Widget build(BuildContext context) {
    if (buttons.isEmpty) return const SizedBox.shrink();
    const gap = 10.0;
    return LayoutBuilder(
      builder: (context, box) {
        final each =
            (box.maxWidth - gap * (buttons.length - 1)) / buttons.length;
        final fits = buttons.every(
          (b) =>
              ownerTextWidth(
                    context,
                    b.label,
                    OwnerButton.style(context, big: b.big),
                  ) +
                  OwnerButton.sidePadding(b.big) * 2 +
                  (b.icon == null ? 0 : 28) <=
              each,
        );
        if (fits) {
          return Row(
            children: [
              for (final (i, b) in buttons.indexed) ...[
                if (i > 0) const SizedBox(width: gap),
                Expanded(child: b),
              ],
            ],
          );
        }
        return Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            for (final (i, b) in buttons.indexed) ...[
              if (i > 0) const SizedBox(height: 8),
              b,
            ],
          ],
        );
      },
    );
  }
}

/// Width [text] needs on one line at the current text size.
double ownerTextWidth(
  BuildContext context,
  String text,
  TextStyle style, {
  TextScaler? scaler,
}) {
  final painter = TextPainter(
    text: TextSpan(text: text, style: style),
    textDirection: Directionality.of(context),
    textScaler: scaler ?? MediaQuery.textScalerOf(context),
    maxLines: 1,
  )..layout();
  final w = painter.width;
  painter.dispose();
  return w.ceilToDouble() + 1;
}

/// Round white icon button, 48 dp.
class OwnerRoundButton extends StatelessWidget {
  const OwnerRoundButton({
    super.key,
    required this.icon,
    required this.label,
    required this.onPressed,
    this.badge = false,
    this.raised = false,
  });

  final IconData icon;

  /// Read by screen readers and shown on long press.
  final String label;
  final VoidCallback onPressed;

  /// Small dot, e.g. when a filter is on.
  final bool badge;

  /// Shadow, for buttons over a map.
  final bool raised;

  @override
  Widget build(BuildContext context) {
    return Tooltip(
      message: label,
      child: Semantics(
        button: true,
        label: label,
        excludeSemantics: true,
        onTap: onPressed,
        child: Material(
          color: context.sg.card,
          elevation: raised ? 4 : 0,
          shadowColor: const Color(0x660A2E33),
          shape: CircleBorder(side: BorderSide(color: context.sg.border)),
          clipBehavior: Clip.antiAlias,
          child: InkWell(
            onTap: onPressed,
            child: SizedBox.square(
              dimension: 48,
              child: Stack(
                alignment: Alignment.center,
                children: [
                  Icon(icon, size: 22, color: ownerLink(context)),
                  if (badge)
                    const PositionedDirectional(
                      top: 11,
                      end: 11,
                      child: CircleAvatar(
                        radius: 5,
                        backgroundColor: Color(0xFFC62828),
                      ),
                    ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// One choice in [OwnerChoices].
class OwnerChoice<T> {
  const OwnerChoice(this.value, this.label, {this.count, this.tone});

  final T value;
  final String label;

  /// Number above the label.
  final int? count;
  final OwnerTone? tone;
}

/// Equal boxes to pick one from ("To do / Done", or counts by group). Goes to
/// two per row when a word would not fit its box.
class OwnerChoices<T> extends StatelessWidget {
  const OwnerChoices({
    super.key,
    required this.choices,
    required this.selected,
    required this.onPick,
  });

  final List<OwnerChoice<T>> choices;
  final T selected;
  final ValueChanged<T> onPick;

  @override
  Widget build(BuildContext context) {
    final counted = choices.any((c) => c.count != null);
    // The small captions under a number stop growing early; the number itself
    // follows the phone's text size.
    final scaler = counted
        ? MediaQuery.textScalerOf(context).clamp(maxScaleFactor: 1.125)
        : MediaQuery.textScalerOf(context);
    final label = counted
        ? OwnerText.sub(context)
            .copyWith(fontSize: 12.5, fontWeight: FontWeight.w700, height: 1.25)
        : OwnerText.body(context).copyWith(fontWeight: FontWeight.w700);
    const gap = 6.0;
    return LayoutBuilder(
      builder: (context, box) {
        final longest = [
          for (final c in choices)
            for (final w in c.label.split(' '))
              ownerTextWidth(context, w, label, scaler: scaler),
        ].fold<double>(0, (a, b) => a > b ? a : b);
        var perRow = choices.length;
        double cell(int n) => (box.maxWidth - gap * (n - 1)) / n;
        if (perRow > 2 && longest + 10 > cell(perRow)) perRow = 2;
        final rows = [
          for (var i = 0; i < choices.length; i += perRow)
            choices.skip(i).take(perRow).toList(),
        ];
        return Column(
          children: [
            for (final (r, row) in rows.indexed) ...[
              if (r > 0) const SizedBox(height: gap),
              IntrinsicHeight(
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    for (final (i, c) in row.indexed) ...[
                      if (i > 0) const SizedBox(width: gap),
                      Expanded(child: _box(context, c, label, scaler)),
                    ],
                  ],
                ),
              ),
            ],
          ],
        );
      },
    );
  }

  Widget _box(
    BuildContext context,
    OwnerChoice<T> c,
    TextStyle label,
    TextScaler scaler,
  ) {
    final on = c.value == selected;
    final dark = Theme.of(context).brightness == Brightness.dark;
    final bg =
        on ? (dark ? AppColors.emerald : AppColors.primary) : context.sg.card;
    final fg = on
        ? (dark ? const Color(0xFF062A2E) : Colors.white)
        : (c.tone == null
            ? context.sg.textPrimary
            : ownerToneText(context, c.tone!));
    return Semantics(
      button: true,
      selected: on,
      child: Material(
        color: bg,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(16),
          side: BorderSide(color: on ? bg : context.sg.border),
        ),
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          onTap: () => onPick(c.value),
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 50),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 4, vertical: 6),
              child: Column(
                mainAxisAlignment: MainAxisAlignment.center,
                children: [
                  if (c.count != null)
                    // Smaller rather than broken: "120" over "0" reads as 120.
                    FittedBox(
                      fit: BoxFit.scaleDown,
                      child: Text(
                        '${c.count}',
                        maxLines: 1,
                        style: OwnerText.head(context).copyWith(
                          fontSize: 20,
                          height: 1.2,
                          fontWeight: FontWeight.w800,
                          color: fg,
                        ),
                      ),
                    ),
                  Text(
                    c.label,
                    textAlign: TextAlign.center,
                    textScaler: scaler,
                    style: label.copyWith(color: fg),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// Search box, at least 52 dp high.
class OwnerSearchField extends StatefulWidget {
  const OwnerSearchField({
    super.key,
    required this.hint,
    required this.onChanged,
    this.initial = '',
    this.autofocus = false,
  });

  final String hint;
  final String initial;
  final ValueChanged<String> onChanged;
  final bool autofocus;

  @override
  State<OwnerSearchField> createState() => _OwnerSearchFieldState();
}

class _OwnerSearchFieldState extends State<OwnerSearchField> {
  late final _text = TextEditingController(text: widget.initial);

  @override
  void dispose() {
    _text.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final border = OutlineInputBorder(
      borderRadius: BorderRadius.circular(18),
      borderSide: BorderSide(color: context.sg.border),
    );
    return TextField(
      controller: _text,
      autofocus: widget.autofocus,
      style: OwnerText.body(context),
      textInputAction: TextInputAction.search,
      onChanged: (v) {
        setState(() {});
        widget.onChanged(v);
      },
      decoration: InputDecoration(
        hintText: widget.hint,
        hintStyle:
            OwnerText.body(context).copyWith(color: context.sg.textSecondary),
        filled: true,
        fillColor: context.sg.card,
        contentPadding: const EdgeInsets.symmetric(vertical: 14),
        constraints: const BoxConstraints(minHeight: 52),
        prefixIcon: Icon(
          Icons.search_rounded,
          size: 22,
          color: context.sg.textSecondary,
        ),
        suffixIcon: _text.text.isEmpty
            ? null
            : IconButton(
                tooltip: context.l10n.owClear,
                icon: const Icon(Icons.close_rounded),
                onPressed: () {
                  _text.clear();
                  setState(() {});
                  widget.onChanged('');
                },
              ),
        border: border,
        enabledBorder: border,
        focusedBorder: border.copyWith(
          borderSide: BorderSide(color: ownerLink(context), width: 1.6),
        ),
      ),
    );
  }
}

/// Message with an optional button: something could not be checked, a filter
/// is on, a company must be chosen.
class OwnerNotice extends StatelessWidget {
  const OwnerNotice({
    super.key,
    required this.text,
    this.tone = OwnerTone.warn,
    this.icon,
    this.action,
    this.onAction,
  });

  final String text;
  final OwnerTone tone;
  final IconData? icon;
  final String? action;
  final VoidCallback? onAction;

  @override
  Widget build(BuildContext context) {
    final c = ownerToneColors(context, tone);
    return Container(
      padding: const EdgeInsetsDirectional.fromSTEB(14, 6, 6, 6),
      constraints: const BoxConstraints(minHeight: 48),
      decoration: BoxDecoration(
        color: c.well,
        borderRadius: BorderRadius.circular(16),
      ),
      child: Row(
        children: [
          if (icon != null) ...[
            Icon(icon, size: 20, color: c.ink),
            const SizedBox(width: 10),
          ],
          Expanded(
            child: Wrap(
              alignment: WrapAlignment.spaceBetween,
              crossAxisAlignment: WrapCrossAlignment.center,
              spacing: 8,
              children: [
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 6),
                  child: Text(
                    text,
                    style: OwnerText.state(context).copyWith(color: c.ink),
                  ),
                ),
                if (action != null)
                  Semantics(
                    button: true,
                    child: InkWell(
                      borderRadius: BorderRadius.circular(12),
                      onTap: onAction,
                      child: Container(
                        constraints: const BoxConstraints(
                          minHeight: 48,
                          minWidth: 48,
                        ),
                        padding: const EdgeInsets.symmetric(horizontal: 8),
                        child: Column(
                          mainAxisSize: MainAxisSize.min,
                          mainAxisAlignment: MainAxisAlignment.center,
                          children: [
                            Text(
                              action!,
                              textAlign: TextAlign.center,
                              style: OwnerText.state(context).copyWith(
                                color: c.ink,
                                fontWeight: FontWeight.w800,
                                decoration: TextDecoration.underline,
                                decorationColor: c.ink,
                              ),
                            ),
                          ],
                        ),
                      ),
                    ),
                  ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

/// Plain line for "nothing here", with an optional button under it.
class OwnerEmpty extends StatelessWidget {
  const OwnerEmpty({super.key, required this.text, this.action, this.onAction});

  final String text;
  final String? action;
  final VoidCallback? onAction;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 4, vertical: 12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            text,
            style: OwnerText.body(context)
                .copyWith(color: context.sg.textSecondary),
          ),
          if (action != null) ...[
            const SizedBox(height: 12),
            OwnerButton(
              label: action!,
              kind: OwnerButtonKind.outline,
              onPressed: onAction,
            ),
          ],
        ],
      ),
    );
  }
}

/// Grey cards while the first load runs.
class OwnerSkeleton extends StatelessWidget {
  const OwnerSkeleton({super.key, this.cards = 4});

  final int cards;

  @override
  Widget build(BuildContext context) {
    return ExcludeSemantics(
      child: Column(
        children: [
          for (var i = 0; i < cards; i++) ...[
            if (i > 0) const SizedBox(height: 12),
            const SgSkeleton(height: 74, width: double.infinity, radius: 20),
          ],
        ],
      ),
    );
  }
}

/// Bottom sheet that scrolls and stays above the keyboard.
Future<T?> showOwnerSheet<T>(
  BuildContext context, {
  required WidgetBuilder builder,
  String? title,
}) {
  return showModalBottomSheet<T>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    showDragHandle: true,
    backgroundColor: context.sg.surface,
    builder: (context) => Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SingleChildScrollView(
        padding: EdgeInsets.fromLTRB(
          16,
          0,
          16,
          16 + MediaQuery.viewPaddingOf(context).bottom,
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          mainAxisSize: MainAxisSize.min,
          children: [
            if (title != null) ...[
              Semantics(
                header: true,
                child: Text(
                  title,
                  style: OwnerText.title(context).copyWith(fontSize: 22),
                ),
              ),
              const SizedBox(height: 12),
            ],
            Builder(builder: builder),
          ],
        ),
      ),
    ),
  );
}

/// Asks before something that cannot be undone. False when dismissed.
Future<bool> showOwnerConfirm(
  BuildContext context, {
  required String title,
  required String body,
  required String yes,
  required String no,
  bool danger = false,
}) async {
  final ok = await showOwnerSheet<bool>(
    context,
    title: title,
    builder: (context) => Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(
          body,
          style:
              OwnerText.body(context).copyWith(color: context.sg.textSecondary),
        ),
        const SizedBox(height: 16),
        OwnerButton(
          label: yes,
          big: true,
          kind: danger ? OwnerButtonKind.danger : OwnerButtonKind.filled,
          onPressed: () => Navigator.of(context).pop(true),
        ),
        const SizedBox(height: 8),
        OwnerButton(
          label: no,
          big: true,
          kind: OwnerButtonKind.outline,
          onPressed: () => Navigator.of(context).pop(false),
        ),
      ],
    ),
  );
  return ok ?? false;
}

/// Opens the phone app; says so when there is no number or no phone app.
Future<void> ownerCall(BuildContext context, String? phone) async {
  final messenger = ScaffoldMessenger.maybeOf(context);
  final l10n = context.l10n;
  void say(String text) => messenger
    ?..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(content: Text(text)));
  if (telUri(phone) == null) return say(l10n.owNoPhone);
  try {
    await launchPhoneCall(phone);
  } catch (_) {
    say(l10n.owCouldNotCall);
  }
}
