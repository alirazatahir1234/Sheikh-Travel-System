import 'dart:ui';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_en.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/config/app_config.dart';
import '../../../core/constants/app_brand.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/app_exception.dart';
import '../../../core/providers/locale_provider.dart';
import '../../../core/providers/theme_provider.dart';
import '../../../shared/widgets/sg_fit_text.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../data/auth_repository.dart';
import '../domain/auth_models.dart';
import '../../dashboard/presentation/dashboard_notifier.dart';
import '../../trips/presentation/trips_notifier.dart';

class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  /// Keys for widget tests: labels and hints repeat the same words, and the
  /// Continue button is a custom InkWell, so tests find these by key.
  static const identifierFieldKey = ValueKey('login-identifier');
  static const passwordFieldKey = ValueKey('login-password');
  static const companyCodeFieldKey = ValueKey('login-company-code');
  static const continueButtonKey = ValueKey('login-continue');

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  static const _brandTeal = Color(0xFF0B3B3C);
  static const _brandTealDeep = Color(0xFF042223);
  static const _brandPrimaryDark = Color(0xFF002425);
  static const _brandMint = Color(0xFF2DD4BF);
  static const _brandMintSoft = Color(0xFF99F6E4);
  static const _lightBg = Color(0xFFF4F8F8);
  static const _lightFieldFill = Color(0xFFF3F6F6);
  static const _lightInk = Color(0xFF151D1D);
  static const _lightMuted = Color(0xFF404848);
  static const _lightOutline = Color(0xFFC0C8C8);
  static const _darkBg = Color(0xFF0C1414);
  static const _darkCard = Color(0xFF131D1E);
  static const _darkFieldFill = Color(0xFF1A2627);
  static const _darkInk = Color(0xFFE2E2E2);
  static const _darkMuted = Color(0xFFC0C8C8);
  static const _darkOutline = Color(0xFF404848);

  final _identifierCtrl = TextEditingController();
  final _passwordCtrl = TextEditingController();
  final _companyCtrl = TextEditingController();
  final _formKey = GlobalKey<FormState>();
  bool _loading = false;
  bool _rememberMe = true;
  bool _obscurePassword = true;

  /// True only after the server answered COMPANY_CODE_REQUIRED for this phone.
  bool _needCompanyCode = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      final stored = ref.read(prefsBoxProvider).get(
            rememberMePrefsKey,
            defaultValue: true,
          );
      if (stored is bool && mounted) {
        setState(() => _rememberMe = stored);
      }
    });
  }

  @override
  void dispose() {
    _identifierCtrl.dispose();
    _passwordCtrl.dispose();
    _companyCtrl.dispose();
    super.dispose();
  }

  /// A different phone must not keep the company code asked for the last one.
  void _onIdentifierChanged(String _) {
    if (!_needCompanyCode) return;
    setState(() {
      _needCompanyCode = false;
      _companyCtrl.clear();
    });
  }

  Future<void> _login() async {
    if (!(_formKey.currentState?.validate() ?? false)) return;
    FocusScope.of(context).unfocus();
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      await ref.read(prefsBoxProvider).put(rememberMePrefsKey, _rememberMe);
      final companyCode =
          _needCompanyCode ? _companyCtrl.text.trim().toLowerCase() : null;
      await ref.read(authRepositoryProvider).login(
            LoginRequest(
              identifier: _identifierCtrl.text.trim(),
              password: _passwordCtrl.text,
              rememberMe: _rememberMe,
              companyCode: companyCode,
            ),
          );
      if (companyCode != null && companyCode.isNotEmpty) {
        await ref
            .read(prefsBoxProvider)
            .put(lastDriverCompanyCodePrefsKey, companyCode);
      }
      // Let the OS offer to save the credentials it just filled.
      TextInput.finishAutofillContext();
      ref.invalidate(dashboardProvider);
      ref.invalidate(tripsProvider);
      if (mounted) context.go('/dashboard');
    } on CompanyCodeRequiredException catch (e) {
      if (!mounted) return;
      setState(() {
        _needCompanyCode = true;
        _error = e.message;
        if (_companyCtrl.text.trim().isEmpty) {
          final saved = ref.read(prefsBoxProvider).get(
                lastDriverCompanyCodePrefsKey,
              );
          _companyCtrl.text = saved is String ? saved : '';
        }
      });
    } catch (e) {
      if (!mounted) return;
      setState(() => _error = formatDioError(e));
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  InputDecoration _inputDecoration({
    required bool isDark,
    required String hintText,
    required IconData prefixIcon,
    Widget? suffixIcon,
  }) {
    final fillColor = isDark ? _darkFieldFill : _lightFieldFill;
    final outlineColor = (isDark ? _darkOutline : _lightOutline)
        .withValues(alpha: isDark ? 0.65 : 0.60);
    final focusColor = isDark ? _brandMint : _brandTeal;
    final mutedColor = isDark ? _darkMuted : _lightMuted;

    OutlineInputBorder border(Color color, {double width = 1.0}) =>
        OutlineInputBorder(
          borderRadius: BorderRadius.circular(14),
          borderSide: BorderSide(color: color, width: width),
        );

    return InputDecoration(
      hintText: hintText,
      hintStyle: TextStyle(
        color: mutedColor.withValues(alpha: 0.72),
        fontSize: 14,
        fontWeight: FontWeight.w400,
      ),
      filled: true,
      fillColor: fillColor,
      prefixIcon: Icon(
        prefixIcon,
        size: 20,
        color: mutedColor.withValues(alpha: 0.85),
      ),
      suffixIcon: suffixIcon,
      contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 15),
      border: border(outlineColor),
      enabledBorder: border(outlineColor),
      focusedBorder: border(focusColor, width: 1.5),
      errorBorder: border(context.sg.danger, width: 1.2),
      focusedErrorBorder: border(context.sg.danger, width: 1.5),
    );
  }

  Widget _fieldLabel(String text, {required Color color}) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 6),
      child: Text(
        text,
        style: TextStyle(
          fontSize: 13,
          height: 18 / 13,
          fontWeight: FontWeight.w600,
          color: color,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    final top = MediaQuery.paddingOf(context).top;
    final bottom = MediaQuery.paddingOf(context).bottom;
    final bgColor = isDark ? _darkBg : _lightBg;
    final cardColor = isDark ? _darkCard : Colors.white;
    final inkColor = isDark ? _darkInk : _lightInk;
    final mutedColor = isDark ? _darkMuted : _lightMuted;
    final outlineColor = isDark ? _darkOutline : _lightOutline;
    final accentLinkColor = isDark ? _brandMint : _brandTeal;
    final l10n = Localizations.of<AppLocalizations>(
          context,
          AppLocalizations,
        ) ??
        AppLocalizationsEn();

    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.light,
      child: Scaffold(
        backgroundColor: bgColor,
        body: CustomScrollView(
          keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
          slivers: [
            SliverToBoxAdapter(
              child: Stack(
                children: [
                  // Unified dark-teal executive hero backdrop extending behind
                  // the top of the floating login card.
                  Positioned(
                    top: 0,
                    left: 0,
                    right: 0,
                    height: top + 196,
                    child: const _ExecutiveHeroBackdrop(),
                  ),
                  Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      // Hero brand lockup
                      Padding(
                        padding: EdgeInsets.fromLTRB(24, top + 36, 24, 30),
                        child: Row(
                          crossAxisAlignment: CrossAxisAlignment.center,
                          children: [
                            Container(
                              width: 56,
                              height: 56,
                              padding: const EdgeInsets.all(6),
                              decoration: BoxDecoration(
                                color: Colors.white,
                                borderRadius: BorderRadius.circular(20),
                                boxShadow: [
                                  BoxShadow(
                                    color: Colors.black.withValues(alpha: 0.16),
                                    blurRadius: 14,
                                    offset: const Offset(0, 4),
                                  ),
                                ],
                              ),
                              child: Image.asset(
                                AppBrand.logoOnLightAsset,
                                fit: BoxFit.contain,
                              ),
                            ),
                            const SizedBox(width: 16),
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  Wrap(
                                    crossAxisAlignment:
                                        WrapCrossAlignment.center,
                                    spacing: 10,
                                    runSpacing: 4,
                                    children: [
                                      const Text(
                                        AppBrand.productName,
                                        style: TextStyle(
                                          fontSize: 28,
                                          height: 34 / 28,
                                          fontWeight: FontWeight.w700,
                                          letterSpacing: -0.5,
                                          color: Colors.white,
                                        ),
                                      ),
                                      Container(
                                        padding: const EdgeInsets.symmetric(
                                          horizontal: 10,
                                          vertical: 3,
                                        ),
                                        decoration: BoxDecoration(
                                          color: _brandMint.withValues(
                                              alpha: 0.15),
                                          borderRadius:
                                              BorderRadius.circular(999),
                                          border: Border.all(
                                            color: _brandMint.withValues(
                                                alpha: 0.32),
                                          ),
                                        ),
                                        child: const Text(
                                          'Enterprise',
                                          style: TextStyle(
                                            fontSize: 12,
                                            height: 16 / 12,
                                            fontWeight: FontWeight.w500,
                                            color: _brandMintSoft,
                                          ),
                                        ),
                                      ),
                                    ],
                                  ),
                                  const SizedBox(height: 4),
                                  const Text(
                                    'Executive Fleet Management',
                                    style: TextStyle(
                                      fontSize: 14,
                                      height: 21 / 14,
                                      fontWeight: FontWeight.w400,
                                      color: _brandMintSoft,
                                    ),
                                  ),
                                ],
                              ),
                            ),
                          ],
                        ),
                      ),
                      // Overlapping floating elevated login card
                      Padding(
                        padding: const EdgeInsets.symmetric(horizontal: 20),
                        child: Center(
                          child: ConstrainedBox(
                            constraints: const BoxConstraints(maxWidth: 440),
                            child: Container(
                              padding: const EdgeInsets.all(24),
                              decoration: BoxDecoration(
                                color: cardColor,
                                borderRadius: BorderRadius.circular(28),
                                border: Border.all(
                                  color: outlineColor.withValues(
                                    alpha: isDark ? 0.42 : 0.32,
                                  ),
                                ),
                                boxShadow: [
                                  BoxShadow(
                                    color: (isDark ? Colors.black : _brandTeal)
                                        .withValues(
                                            alpha: isDark ? 0.35 : 0.16),
                                    blurRadius: 48,
                                    spreadRadius: -12,
                                    offset: const Offset(0, 20),
                                  ),
                                ],
                              ),
                              child: Form(
                                key: _formKey,
                                child: AutofillGroup(
                                  child: Column(
                                    crossAxisAlignment:
                                        CrossAxisAlignment.stretch,
                                    children: [
                                      Text(
                                        'Welcome back',
                                        style: TextStyle(
                                          fontSize: 24,
                                          height: 30 / 24,
                                          fontWeight: FontWeight.w700,
                                          letterSpacing: -0.35,
                                          color: inkColor,
                                        ),
                                      ),
                                      const SizedBox(height: 6),
                                      Text(
                                        'Use your work email or phone number',
                                        style: TextStyle(
                                          fontSize: 14,
                                          height: 21 / 14,
                                          fontWeight: FontWeight.w400,
                                          color: mutedColor,
                                        ),
                                      ),
                                      const SizedBox(height: 24),
                                      _fieldLabel(
                                        'Email or phone',
                                        color: inkColor,
                                      ),
                                      // Inline fields on login — sheet entry is awkward on
                                      // emulator / first-run and blocked adb/UI automation.
                                      sgImeSafeTextFormField(
                                        key: LoginScreen.identifierFieldKey,
                                        controller: _identifierCtrl,
                                        keyboardType:
                                            TextInputType.emailAddress,
                                        textInputAction: TextInputAction.next,
                                        autofillHints: const [
                                          AutofillHints.username,
                                        ],
                                        onChanged: _onIdentifierChanged,
                                        decoration: _inputDecoration(
                                          isDark: isDark,
                                          hintText: 'Email or phone',
                                          prefixIcon:
                                              Icons.person_outline_rounded,
                                        ),
                                        validator: (v) =>
                                            (v == null || v.trim().isEmpty)
                                                ? 'Email or phone is required'
                                                : null,
                                      ),
                                      const SizedBox(height: 16),
                                      _fieldLabel('Password', color: inkColor),
                                      sgImeSafeTextFormField(
                                        key: LoginScreen.passwordFieldKey,
                                        controller: _passwordCtrl,
                                        obscureText: _obscurePassword,
                                        keyboardType:
                                            TextInputType.visiblePassword,
                                        textInputAction: _needCompanyCode
                                            ? TextInputAction.next
                                            : TextInputAction.done,
                                        autofillHints: const [
                                          AutofillHints.password,
                                        ],
                                        onFieldSubmitted: (_) => _login(),
                                        decoration: _inputDecoration(
                                          isDark: isDark,
                                          hintText: 'Password',
                                          prefixIcon:
                                              Icons.lock_outline_rounded,
                                          suffixIcon: IconButton(
                                            tooltip: _obscurePassword
                                                ? 'Show password'
                                                : 'Hide password',
                                            onPressed: () => setState(
                                              () => _obscurePassword =
                                                  !_obscurePassword,
                                            ),
                                            icon: Icon(
                                              _obscurePassword
                                                  ? Icons.visibility_outlined
                                                  : Icons
                                                      .visibility_off_outlined,
                                              size: 20,
                                              color: mutedColor,
                                            ),
                                          ),
                                        ),
                                        validator: (v) =>
                                            (v == null || v.isEmpty)
                                                ? 'Password is required'
                                                : null,
                                      ),
                                      if (_needCompanyCode) ...[
                                        const SizedBox(height: 16),
                                        _fieldLabel(
                                          'Company code',
                                          color: inkColor,
                                        ),
                                        sgImeSafeTextFormField(
                                          key: LoginScreen.companyCodeFieldKey,
                                          controller: _companyCtrl,
                                          keyboardType: TextInputType.text,
                                          textInputAction: TextInputAction.done,
                                          onFieldSubmitted: (_) => _login(),
                                          decoration: _inputDecoration(
                                            isDark: isDark,
                                            hintText: 'Ask your company admin',
                                            prefixIcon: Icons.business_outlined,
                                          ),
                                          validator: (v) =>
                                              (v == null || v.trim().isEmpty)
                                                  ? 'Company code is required'
                                                  : null,
                                        ),
                                      ],
                                      const SizedBox(height: 10),
                                      Row(
                                        children: [
                                          InkWell(
                                            borderRadius:
                                                BorderRadius.circular(8),
                                            onTap: () => setState(
                                              () => _rememberMe = !_rememberMe,
                                            ),
                                            child: Padding(
                                              padding:
                                                  const EdgeInsets.symmetric(
                                                vertical: 8,
                                                horizontal: 2,
                                              ),
                                              child: Row(
                                                mainAxisSize: MainAxisSize.min,
                                                children: [
                                                  SizedBox(
                                                    width: 20,
                                                    height: 20,
                                                    child: Checkbox(
                                                      value: _rememberMe,
                                                      activeColor: isDark
                                                          ? _brandMint
                                                          : _brandTeal,
                                                      checkColor: isDark
                                                          ? _brandTealDeep
                                                          : Colors.white,
                                                      side: BorderSide(
                                                        color: outlineColor,
                                                        width: 1.4,
                                                      ),
                                                      shape:
                                                          RoundedRectangleBorder(
                                                        borderRadius:
                                                            BorderRadius
                                                                .circular(6),
                                                      ),
                                                      materialTapTargetSize:
                                                          MaterialTapTargetSize
                                                              .shrinkWrap,
                                                      onChanged: (v) =>
                                                          setState(
                                                        () => _rememberMe =
                                                            v ?? true,
                                                      ),
                                                    ),
                                                  ),
                                                  const SizedBox(width: 8),
                                                  Text(
                                                    'Remember me',
                                                    style: TextStyle(
                                                      fontSize: 13,
                                                      fontWeight:
                                                          FontWeight.w500,
                                                      color: mutedColor,
                                                    ),
                                                  ),
                                                ],
                                              ),
                                            ),
                                          ),
                                          const SizedBox(width: 8),
                                          // Expanded so a narrow screen or a
                                          // large text scale wraps the link
                                          // instead of overflowing the row.
                                          Expanded(
                                            child: Align(
                                              alignment: AlignmentDirectional
                                                  .centerEnd,
                                              child: TextButton(
                                                onPressed: () => context
                                                    .push('/forgot-password'),
                                                style: TextButton.styleFrom(
                                                  padding: const EdgeInsets
                                                      .symmetric(
                                                    horizontal: 8,
                                                    vertical: 6,
                                                  ),
                                                  minimumSize: Size.zero,
                                                  tapTargetSize:
                                                      MaterialTapTargetSize
                                                          .shrinkWrap,
                                                ),
                                                child: SgFitText(
                                                  child: Text(
                                                    'Forgot password?',
                                                    textAlign: TextAlign.end,
                                                    style: TextStyle(
                                                      fontSize: 13,
                                                      fontWeight:
                                                          FontWeight.w600,
                                                      color: accentLinkColor,
                                                    ),
                                                  ),
                                                ),
                                              ),
                                            ),
                                          ),
                                        ],
                                      ),
                                      if (_error != null) ...[
                                        const SizedBox(height: 12),
                                        Container(
                                          padding: const EdgeInsets.all(12),
                                          decoration: BoxDecoration(
                                            color: context.sg.danger
                                                .withValues(alpha: 0.08),
                                            borderRadius:
                                                BorderRadius.circular(14),
                                            border: Border.all(
                                              color: context.sg.danger
                                                  .withValues(alpha: 0.24),
                                            ),
                                          ),
                                          child: Row(
                                            children: [
                                              Icon(
                                                Icons.error_outline_rounded,
                                                color: context.sg.danger,
                                                size: 18,
                                              ),
                                              const SizedBox(width: 8),
                                              Expanded(
                                                child: Text(
                                                  _error!,
                                                  style: TextStyle(
                                                    color: context.sg.danger,
                                                    fontSize: 13,
                                                    fontWeight: FontWeight.w600,
                                                    height: 1.35,
                                                  ),
                                                ),
                                              ),
                                            ],
                                          ),
                                        ),
                                      ],
                                      const SizedBox(height: 20),
                                      // Full-width pill gradient Continue button
                                      DecoratedBox(
                                        decoration: BoxDecoration(
                                          gradient: LinearGradient(
                                            begin: Alignment.topCenter,
                                            end: Alignment.bottomCenter,
                                            colors: isDark
                                                ? const [
                                                    Color(0xFF146365),
                                                    _brandTeal,
                                                  ]
                                                : const [
                                                    _brandTeal,
                                                    _brandPrimaryDark,
                                                  ],
                                          ),
                                          borderRadius:
                                              BorderRadius.circular(999),
                                          border: isDark
                                              ? Border.all(
                                                  color: _brandMint.withValues(
                                                      alpha: 0.30),
                                                )
                                              : null,
                                          boxShadow: [
                                            BoxShadow(
                                              color: _brandTeal.withValues(
                                                  alpha: 0.26),
                                              blurRadius: 16,
                                              offset: const Offset(0, 6),
                                            ),
                                          ],
                                        ),
                                        child: Material(
                                          color: Colors.transparent,
                                          child: InkWell(
                                            key: LoginScreen.continueButtonKey,
                                            borderRadius:
                                                BorderRadius.circular(999),
                                            onTap: _loading ? null : _login,
                                            child: Container(
                                              height: 50,
                                              alignment: Alignment.center,
                                              child: _loading
                                                  ? const SizedBox(
                                                      width: 20,
                                                      height: 20,
                                                      child:
                                                          CircularProgressIndicator(
                                                        strokeWidth: 2.2,
                                                        valueColor:
                                                            AlwaysStoppedAnimation(
                                                          Colors.white,
                                                        ),
                                                      ),
                                                    )
                                                  : const Text(
                                                      'Continue',
                                                      style: TextStyle(
                                                        fontSize: 15,
                                                        height: 20 / 15,
                                                        fontWeight:
                                                            FontWeight.w600,
                                                        color: Colors.white,
                                                      ),
                                                    ),
                                            ),
                                          ),
                                        ),
                                      ),
                                    ],
                                  ),
                                ),
                              ),
                            ),
                          ),
                        ),
                      ),
                    ],
                  ),
                ],
              ),
            ),
            // Minimal balanced footer pinned to bottom when space allows
            SliverFillRemaining(
              hasScrollBody: false,
              child: Align(
                alignment: Alignment.bottomCenter,
                child: Padding(
                  padding: EdgeInsets.fromLTRB(20, 28, 20, bottom + 16),
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Row(
                        mainAxisAlignment: MainAxisAlignment.center,
                        children: [
                          TextButton(
                            onPressed: () => context.push('/legal/terms'),
                            style: TextButton.styleFrom(
                              padding: const EdgeInsets.symmetric(
                                horizontal: 8,
                                vertical: 4,
                              ),
                              minimumSize: Size.zero,
                              tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                            ),
                            child: Text(
                              l10n.termsShort,
                              style: TextStyle(
                                fontSize: 12,
                                fontWeight: FontWeight.w500,
                                color: mutedColor,
                              ),
                            ),
                          ),
                          Text(
                            '·',
                            style: TextStyle(
                              fontSize: 12,
                              color: mutedColor.withValues(alpha: 0.7),
                            ),
                          ),
                          TextButton(
                            onPressed: () => context.push('/legal/privacy'),
                            style: TextButton.styleFrom(
                              padding: const EdgeInsets.symmetric(
                                horizontal: 8,
                                vertical: 4,
                              ),
                              minimumSize: Size.zero,
                              tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                            ),
                            child: Text(
                              l10n.privacyShort,
                              style: TextStyle(
                                fontSize: 12,
                                fontWeight: FontWeight.w500,
                                color: mutedColor,
                              ),
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 6),
                      Text(
                        'v${AppConfig.appVersion}',
                        textAlign: TextAlign.center,
                        style: TextStyle(
                          fontSize: 12,
                          height: 16 / 12,
                          fontWeight: FontWeight.w500,
                          fontFamily: 'monospace',
                          fontFeatures: const [FontFeature.tabularFigures()],
                          color: mutedColor.withValues(alpha: 0.72),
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
    );
  }
}

/// Atmospheric dark-teal executive hero backdrop matching the web mockup's
/// deep emerald-teal gradient without external network image dependencies.
class _ExecutiveHeroBackdrop extends StatelessWidget {
  const _ExecutiveHeroBackdrop();

  @override
  Widget build(BuildContext context) {
    return ClipRect(
      child: DecoratedBox(
        decoration: const BoxDecoration(
          gradient: LinearGradient(
            begin: Alignment.topLeft,
            end: Alignment.bottomRight,
            colors: [
              Color(0xFF0B3B3C),
              Color(0xFF072D2E),
              Color(0xFF042223),
            ],
            stops: [0.0, 0.58, 1.0],
          ),
        ),
        child: Stack(
          fit: StackFit.expand,
          children: [
            // Soft top-right mint ambient sheen
            Positioned(
              top: -54,
              right: -42,
              child: Container(
                width: 220,
                height: 220,
                decoration: BoxDecoration(
                  shape: BoxShape.circle,
                  gradient: RadialGradient(
                    colors: [
                      const Color(0xFF2DD4BF).withValues(alpha: 0.16),
                      const Color(0xFF2DD4BF).withValues(alpha: 0.0),
                    ],
                  ),
                ),
              ),
            ),
            // Subtle lower-left gold/teal depth glow
            Positioned(
              bottom: -60,
              left: -30,
              child: Container(
                width: 190,
                height: 190,
                decoration: BoxDecoration(
                  shape: BoxShape.circle,
                  gradient: RadialGradient(
                    colors: [
                      const Color(0xFFC9A86A).withValues(alpha: 0.09),
                      const Color(0xFFC9A86A).withValues(alpha: 0.0),
                    ],
                  ),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
