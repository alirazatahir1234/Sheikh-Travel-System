import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:package_info_plus/package_info_plus.dart';
import '../../../core/constants/app_brand.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_brand_loader.dart';
import '../data/auth_repository.dart';
import 'onboarding_screen.dart';

/// Long enough for the logo animation to register, short enough not to add
/// a fixed 2 s to every cold start (it followed the native splash and the
/// integrity-check loader).
const kSplashMinDisplay = Duration(milliseconds: 700);
const kSplashMaxAuthWait = Duration(seconds: 3);
const kSplashTagline = 'Executive Fleet Management';

/// Resolves post-splash route (testable).
String resolveSplashRoute({
  required bool isLoggedIn,
  required bool sessionExpired,
  required bool onboardingComplete,
}) {
  if (isLoggedIn) return '/dashboard';
  if (sessionExpired) return '/session-expired';
  if (!onboardingComplete) return '/onboarding';
  return '/login';
}

/// Brief branded splash while session restore completes.
class SplashScreen extends ConsumerStatefulWidget {
  const SplashScreen({super.key});

  @override
  ConsumerState<SplashScreen> createState() => _SplashScreenState();
}

class _SplashScreenState extends ConsumerState<SplashScreen>
    with SingleTickerProviderStateMixin {
  late final AnimationController _logoCtrl;
  late final Animation<double> _logoFade;
  late final Animation<double> _logoScale;
  String? _versionLabel;

  @override
  void initState() {
    super.initState();
    _logoCtrl = AnimationController(
      vsync: this,
      duration: const Duration(milliseconds: 450),
    );
    _logoFade = CurvedAnimation(parent: _logoCtrl, curve: Curves.easeOut);
    _logoScale = Tween<double>(begin: 0.92, end: 1).animate(
      CurvedAnimation(parent: _logoCtrl, curve: Curves.easeOutCubic),
    );
    unawaited(_logoCtrl.forward());
    unawaited(_loadVersion());
    WidgetsBinding.instance.addPostFrameCallback((_) => _route());
  }

  Future<void> _loadVersion() async {
    try {
      final info = await PackageInfo.fromPlatform();
      if (mounted) setState(() => _versionLabel = 'v ${info.version}');
    } catch (_) {}
  }

  Future<void> _route() async {
    final started = DateTime.now();
    final auth = ref.read(authRepositoryProvider);

    while (auth.isLoading) {
      if (DateTime.now().difference(started) >= kSplashMaxAuthWait) break;
      await Future<void>.delayed(const Duration(milliseconds: 50));
      if (!mounted) return;
    }

    final elapsed = DateTime.now().difference(started);
    final remaining = kSplashMinDisplay - elapsed;
    if (remaining > Duration.zero) {
      await Future<void>.delayed(remaining);
    }
    if (!mounted) return;

    final onboarded = await isOnboardingComplete();
    if (!mounted) return;

    final destination = resolveSplashRoute(
      isLoggedIn: auth.isLoggedIn,
      sessionExpired: auth.sessionExpired,
      onboardingComplete: onboarded,
    );
    context.go(destination);
  }

  @override
  void dispose() {
    _logoCtrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return Scaffold(
      body: SplashBrandPanel(
        isDark: isDark,
        logoFade: _logoFade,
        logoScale: _logoScale,
        versionLabel: _versionLabel,
      ),
    );
  }
}

/// Brand layout shared by splash screen and widget tests.
class SplashBrandPanel extends StatelessWidget {
  const SplashBrandPanel({
    super.key,
    required this.isDark,
    required this.logoFade,
    required this.logoScale,
    this.versionLabel,
  });

  final bool isDark;
  final Animation<double> logoFade;
  final Animation<double> logoScale;
  final String? versionLabel;

  @override
  Widget build(BuildContext context) {
    return DecoratedBox(
      decoration: BoxDecoration(
        gradient: LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: isDark
              ? [AppColors.splashNavyTop, AppColors.splashNavyBottom]
              : [AppColors.splashLightTop, AppColors.splashLightBottom],
        ),
      ),
      child: Stack(
        fit: StackFit.expand,
        children: [
          // Mint glow at bottom — executive ambient light
          Align(
            alignment: Alignment.bottomCenter,
            child: Container(
              height: 260,
              decoration: BoxDecoration(
                gradient: RadialGradient(
                  center: Alignment.bottomCenter,
                  radius: 1.2,
                  colors: isDark
                      ? [
                          AppColors.primaryLight.withValues(alpha: 0.18),
                          Colors.transparent,
                        ]
                      : [
                          AppColors.primaryLight.withValues(alpha: 0.12),
                          Colors.transparent,
                        ],
                ),
              ),
            ),
          ),
          SafeArea(
            child: Center(
              child: Padding(
                padding: const EdgeInsets.symmetric(horizontal: 32),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    // Official SheikhGo logo with fade + scale animation
                    FadeTransition(
                      opacity: logoFade,
                      child: ScaleTransition(
                        scale: logoScale,
                        child: Image.asset(
                          isDark
                              ? AppBrand.logoAsset
                              : AppBrand.logoOnLightAsset,
                          width: 140,
                          height: 140,
                          fit: BoxFit.contain,
                        ),
                      ),
                    ),
                    const SizedBox(height: 20),
                    Text(
                      'SheikhGo',
                      textAlign: TextAlign.center,
                      style: TextStyle(
                        fontSize: 28,
                        fontWeight: FontWeight.w800,
                        letterSpacing: -0.5,
                        color: isDark ? Colors.white : context.sg.textPrimary,
                      ),
                    ),
                    const SizedBox(height: 6),
                    // Mint accent divider
                    Container(
                      width: 40,
                      height: 3,
                      decoration: BoxDecoration(
                        color: AppColors.primaryLight,
                        borderRadius: BorderRadius.circular(2),
                      ),
                    ),
                    const SizedBox(height: 10),
                    Text(
                      kSplashTagline,
                      textAlign: TextAlign.center,
                      style: TextStyle(
                        fontSize: 13,
                        fontWeight: FontWeight.w600,
                        letterSpacing: 1.2,
                        color: isDark
                            ? AppColors.primaryLight.withValues(alpha: 0.85)
                            : context.sg.textSecondary,
                      ),
                    ),
                    const SizedBox(height: 32),
                    // Animated arc loader below logo
                    const SgProgressLoader(size: SgLoaderSize.sm),
                    if (versionLabel != null) ...[
                      const SizedBox(height: 16),
                      Text(
                        versionLabel!,
                        style: TextStyle(
                          fontSize: 11,
                          fontWeight: FontWeight.w500,
                          color: isDark
                              ? Colors.white.withValues(alpha: 0.35)
                              : context.sg.textMuted,
                        ),
                      ),
                    ],
                  ],
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
