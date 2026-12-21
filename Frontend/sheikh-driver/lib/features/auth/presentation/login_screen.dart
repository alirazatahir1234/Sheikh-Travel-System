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
import '../../../shared/widgets/sg_ui.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../data/auth_repository.dart';
import '../domain/auth_models.dart';
import '../../dashboard/presentation/dashboard_notifier.dart';
import '../../trips/presentation/trips_notifier.dart';

class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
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
    } on PasswordChangeRequiredException catch (e) {
      if (!mounted) return;
      context.go('/reset-password', extra: {'ticket': e.ticket});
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

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final top = MediaQuery.paddingOf(context).top;

    return Scaffold(
      backgroundColor: p.surface,
      body: Column(
        children: [
          // Brand hero — matches splash navy, modern ride-hailing pattern.
          Container(
            width: double.infinity,
            padding: EdgeInsets.fromLTRB(24, top + 28, 24, 36),
            decoration: const BoxDecoration(
              gradient: LinearGradient(
                begin: Alignment.topLeft,
                end: Alignment.bottomRight,
                colors: [
                  AppColors.splashNavyTop,    // Deep Ink #0A2E33
                  AppColors.splashNavyBottom, // Dark Teal #0E4B52
                  const Color(0xFF0E4B52),
                ],
              ),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Container(
                  width: 64,
                  height: 64,
                  padding: const EdgeInsets.all(10),
                  decoration: BoxDecoration(
                    color: Colors.white.withValues(alpha: 0.12),
                    borderRadius: BorderRadius.circular(AppRadii.lg),
                    border:
                        Border.all(color: Colors.white.withValues(alpha: 0.18)),
                  ),
                  child: Image.asset(
                    AppBrand.logoAsset,
                    fit: BoxFit.contain,
                  ),
                ),
                const SizedBox(height: 20),
                ClipRRect(
                  borderRadius: BorderRadius.circular(AppRadii.lg),
                  child: BackdropFilter(
                    filter: ImageFilter.blur(sigmaX: 12, sigmaY: 12),
                    child: Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 14,
                        vertical: 12,
                      ),
                      decoration: BoxDecoration(
                        color: Colors.white.withValues(alpha: 0.10),
                        borderRadius: BorderRadius.circular(AppRadii.lg),
                        border: Border.all(
                          color: Colors.white.withValues(alpha: 0.18),
                        ),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            'SheikhGo',
                            style: Theme.of(context)
                                .textTheme
                                .headlineMedium
                                ?.copyWith(
                                  color: Colors.white,
                                  fontWeight: FontWeight.w800,
                                  letterSpacing: -0.5,
                                ),
                          ),
                          const SizedBox(height: 6),
                          Text(
                            'Executive Fleet Management',
                            style:
                                Theme.of(context).textTheme.bodyLarge?.copyWith(
                                      color: const Color(0xFF26C6B2)
                                          .withValues(alpha: 0.85),
                                      fontWeight: FontWeight.w600,
                                      letterSpacing: 0.5,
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
          Expanded(
            child: Transform.translate(
              offset: const Offset(0, -18),
              child: SingleChildScrollView(
                padding: const EdgeInsets.fromLTRB(20, 0, 20, 24),
                child: Form(
                  key: _formKey,
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      AutofillGroup(
                        child: SgCard(
                        padding: const EdgeInsets.fromLTRB(18, 20, 18, 18),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.stretch,
                          children: [
                            Text(
                              'Welcome back',
                              style: Theme.of(context)
                                  .textTheme
                                  .titleLarge
                                  ?.copyWith(
                                    color: p.textPrimary,
                                    fontWeight: FontWeight.w800,
                                    letterSpacing: -0.35,
                                  ),
                            ),
                            const SizedBox(height: 6),
                            Text(
                              'Use your work email or phone number',
                              style: Theme.of(context)
                                  .textTheme
                                  .bodyMedium
                                  ?.copyWith(
                                    color: p.textSecondary,
                                    height: 1.35,
                                  ),
                            ),
                            const SizedBox(height: 20),
                            // Inline fields on login — sheet entry is awkward on
                            // emulator / first-run and blocked adb/UI automation.
                            sgImeSafeTextFormField(
                              controller: _identifierCtrl,
                              keyboardType: TextInputType.emailAddress,
                              textInputAction: TextInputAction.next,
                              autofillHints: const [AutofillHints.username],
                              onChanged: _onIdentifierChanged,
                              decoration: const InputDecoration(
                                labelText: 'Email or phone',
                                hintText: 'email or 03021234567',
                                prefixIcon: Icon(Icons.person_outline_rounded),
                              ),
                              validator: (v) => (v == null || v.trim().isEmpty)
                                  ? 'Email or phone is required'
                                  : null,
                            ),
                            const SizedBox(height: 12),
                            sgImeSafeTextFormField(
                              controller: _passwordCtrl,
                              obscureText: _obscurePassword,
                              keyboardType: TextInputType.visiblePassword,
                              textInputAction: TextInputAction.done,
                              autofillHints: const [AutofillHints.password],
                              onFieldSubmitted: (_) => _login(),
                              decoration: InputDecoration(
                                labelText: 'Password',
                                prefixIcon:
                                    const Icon(Icons.lock_outline_rounded),
                                suffixIcon: IconButton(
                                  tooltip: _obscurePassword ? 'Show' : 'Hide',
                                  onPressed: () => setState(
                                    () => _obscurePassword = !_obscurePassword,
                                  ),
                                  icon: Icon(
                                    _obscurePassword
                                        ? Icons.visibility_outlined
                                        : Icons.visibility_off_outlined,
                                  ),
                                ),
                              ),
                              validator: (v) => (v == null || v.isEmpty)
                                  ? 'Password is required'
                                  : null,
                            ),
                            if (_needCompanyCode) ...[
                              const SizedBox(height: 12),
                              sgImeSafeTextFormField(
                                controller: _companyCtrl,
                                keyboardType: TextInputType.text,
                                textInputAction: TextInputAction.done,
                                onFieldSubmitted: (_) => _login(),
                                decoration: const InputDecoration(
                                  labelText: 'Company code',
                                  hintText: 'Ask your company admin',
                                  prefixIcon: Icon(Icons.business_outlined),
                                ),
                                validator: (v) =>
                                    (v == null || v.trim().isEmpty)
                                        ? 'Company code is required'
                                        : null,
                              ),
                            ],
                            const SizedBox(height: 8),
                            Row(
                              children: [
                                InkWell(
                                  borderRadius: BorderRadius.circular(8),
                                  onTap: () => setState(
                                      () => _rememberMe = !_rememberMe),
                                  child: Padding(
                                    padding: const EdgeInsets.symmetric(
                                        horizontal: 8, vertical: 12),
                                    child: Row(
                                      mainAxisSize: MainAxisSize.min,
                                      children: [
                                        SizedBox(
                                          height: 24,
                                          width: 24,
                                          child: Checkbox(
                                            value: _rememberMe,
                                            onChanged: (v) => setState(
                                                () => _rememberMe = v ?? true),
                                          ),
                                        ),
                                        const SizedBox(width: 8),
                                        Text(
                                          'Remember me',
                                          style: Theme.of(context)
                                              .textTheme
                                              .bodyMedium
                                              ?.copyWith(
                                                color: p.textSecondary,
                                              ),
                                        ),
                                      ],
                                    ),
                                  ),
                                ),
                                const Spacer(),
                                TextButton(
                                  onPressed: () =>
                                      context.push('/forgot-password'),
                                  child: const Text(
                                    'Forgot?',
                                    style: TextStyle(
                                      fontSize: 13,
                                      fontWeight: FontWeight.w800,
                                      color: AppColors.primary,
                                    ),
                                  ),
                                ),
                              ],
                            ),
                            if (_error != null) ...[
                              const SizedBox(height: 8),
                              Container(
                                padding: const EdgeInsets.all(12),
                                decoration: BoxDecoration(
                                  color:
                                      AppColors.error.withValues(alpha: 0.08),
                                  borderRadius:
                                      BorderRadius.circular(AppRadii.sm),
                                  border: Border.all(
                                    color:
                                        AppColors.error.withValues(alpha: 0.22),
                                  ),
                                ),
                                child: Row(
                                  children: [
                                    const Icon(Icons.error_outline,
                                        color: AppColors.error, size: 18),
                                    const SizedBox(width: 8),
                                    Expanded(
                                      child: Text(
                                        _error!,
                                        style: const TextStyle(
                                          color: AppColors.error,
                                          fontSize: 13,
                                          fontWeight: FontWeight.w600,
                                          height: 1.3,
                                        ),
                                      ),
                                    ),
                                  ],
                                ),
                              ),
                            ],
                            const SizedBox(height: 16),
                            SgPrimaryButton(
                              label: 'Continue',
                              loading: _loading,
                              onPressed: _login,
                            ),
                          ],
                        ),
                      ),
                      ),
                      const SizedBox(height: 16),
                      Row(
                        mainAxisAlignment: MainAxisAlignment.center,
                        children: [
                          TextButton(
                            onPressed: () => context.push('/legal/terms'),
                            child: Text(
                              (Localizations.of<AppLocalizations>(
                                        context,
                                        AppLocalizations,
                                      ) ??
                                      AppLocalizationsEn())
                                  .termsShort,
                              style: TextStyle(
                                fontSize: 12,
                                color: p.textSecondary,
                              ),
                            ),
                          ),
                          Text('·', style: TextStyle(color: p.textMuted)),
                          TextButton(
                            onPressed: () => context.push('/legal/privacy'),
                            child: Text(
                              (Localizations.of<AppLocalizations>(
                                        context,
                                        AppLocalizations,
                                      ) ??
                                      AppLocalizationsEn())
                                  .privacyShort,
                              style: TextStyle(
                                fontSize: 12,
                                color: p.textSecondary,
                              ),
                            ),
                          ),
                        ],
                      ),
                      Text(
                        'v${AppConfig.appVersion}',
                        textAlign: TextAlign.center,
                        style: TextStyle(fontSize: 11, color: p.textMuted),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
