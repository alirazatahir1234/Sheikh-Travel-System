import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:permission_handler/permission_handler.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../../../core/constants/app_brand.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';

const _kOnboardingCompleteKey = 'onboarding_complete';

/// Check if onboarding has been completed.
Future<bool> isOnboardingComplete() async {
  final prefs = await SharedPreferences.getInstance();
  return prefs.getBool(_kOnboardingCompleteKey) ?? false;
}

/// Mark onboarding as completed.
Future<void> markOnboardingComplete() async {
  final prefs = await SharedPreferences.getInstance();
  await prefs.setBool(_kOnboardingCompleteKey, true);
}

class _OnboardingPage {
  final IconData icon;
  final String title;
  final String subtitle;
  final String description;
  final Color iconBgColor;

  const _OnboardingPage({
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.description,
    required this.iconBgColor,
  });
}

const _pages = [
  _OnboardingPage(
    icon: Icons.gps_fixed_rounded,
    title: 'Continuous GPS',
    subtitle: 'Real-time Fleet Tracking',
    description:
        'Enable GPS to share your live location with dispatch. Required '
        'for trip assignments, navigation, and RTA compliance.',
    iconBgColor: Color(0xFF0E4B52),
  ),
  _OnboardingPage(
    icon: Icons.notifications_active_rounded,
    title: 'Instant Dispatch',
    subtitle: 'Never Miss a VIP Booking',
    description:
        'Allow notifications for real-time trip alerts, dispatch requests, '
        'safety warnings, and compliance reminders.',
    iconBgColor: Color(0xFF26C6B2),
  ),
  _OnboardingPage(
    icon: Icons.camera_alt_rounded,
    title: 'Camera & QR Scan',
    subtitle: 'Vehicle Inspection & Fuel',
    description: 'Camera access is needed for 14-point pre-trip inspections, '
        'fuel receipt OCR scanning, and document uploads.',
    iconBgColor: Color(0xFF0E4B52),
  ),
];

class OnboardingScreen extends ConsumerStatefulWidget {
  const OnboardingScreen({super.key});

  @override
  ConsumerState<OnboardingScreen> createState() => _OnboardingScreenState();
}

class _OnboardingScreenState extends ConsumerState<OnboardingScreen> {
  final _pageController = PageController();
  int _currentPage = 0;

  @override
  void dispose() {
    _pageController.dispose();
    super.dispose();
  }

  Future<void> _requestPermissionAndNext() async {
    // Request relevant permission for current page
    switch (_currentPage) {
      case 0: // GPS
        await Permission.locationAlways.request();
        break;
      case 1: // Notifications
        await Permission.notification.request();
        break;
      case 2: // Camera
        await Permission.camera.request();
        break;
    }
    _goNext();
  }

  void _goNext() {
    if (_currentPage < _pages.length - 1) {
      _pageController.nextPage(
        duration: const Duration(milliseconds: 350),
        curve: Curves.easeOutCubic,
      );
    } else {
      _complete();
    }
  }

  Future<void> _complete() async {
    await markOnboardingComplete();
    if (mounted) context.go('/login');
  }

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final isDark = Theme.of(context).brightness == Brightness.dark;

    return Scaffold(
      backgroundColor: p.surface,
      body: SafeArea(
        child: Column(
          children: [
            // Top bar with logo and skip
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 12, 12, 0),
              child: Row(
                children: [
                  Image.asset(
                    isDark ? AppBrand.logoAsset : AppBrand.logoOnLightAsset,
                    width: 36,
                    height: 36,
                  ),
                  const SizedBox(width: 10),
                  Text(
                    'SheikhGo',
                    style: TextStyle(
                      fontSize: 18,
                      fontWeight: FontWeight.w800,
                      color: p.textPrimary,
                    ),
                  ),
                  const Spacer(),
                  TextButton(
                    onPressed: _complete,
                    child: Text(
                      context.l10n.onboardingSkip,
                      style: TextStyle(
                        fontSize: 14,
                        fontWeight: FontWeight.w600,
                        color: p.textSecondary,
                      ),
                    ),
                  ),
                ],
              ),
            ),

            // Page content
            Expanded(
              child: PageView.builder(
                controller: _pageController,
                itemCount: _pages.length,
                onPageChanged: (i) => setState(() => _currentPage = i),
                physics: const BouncingScrollPhysics(),
                itemBuilder: (context, index) {
                  final page = _pages[index];
                  return _OnboardingPageView(page: page, isDark: isDark);
                },
              ),
            ),

            // Page indicator + buttons
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 0, 20, 24),
              child: Column(
                children: [
                  // Dots
                  Row(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: List.generate(
                      _pages.length,
                      (i) => AnimatedContainer(
                        duration: const Duration(milliseconds: 300),
                        margin: const EdgeInsets.symmetric(horizontal: 4),
                        width: i == _currentPage ? 28 : 8,
                        height: 8,
                        decoration: BoxDecoration(
                          color: i == _currentPage
                              ? AppColors.primary
                              : AppColors.primary.withValues(alpha: 0.2),
                          borderRadius: BorderRadius.circular(4),
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(height: 24),

                  // Allow permission button
                  SizedBox(
                    width: double.infinity,
                    height: 52,
                    child: FilledButton(
                      onPressed: _requestPermissionAndNext,
                      style: FilledButton.styleFrom(
                        backgroundColor: AppColors.primary,
                        foregroundColor: Colors.white,
                        shape: RoundedRectangleBorder(
                          borderRadius: BorderRadius.circular(AppRadii.lg),
                        ),
                      ),
                      child: Text(
                        _currentPage < _pages.length - 1
                            ? 'Allow & Continue'
                            : 'Get Started',
                        style: const TextStyle(
                          fontSize: 16,
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(height: 10),

                  // Not now
                  if (_currentPage < _pages.length - 1)
                    TextButton(
                      onPressed: _goNext,
                      child: Text(
                        context.l10n.notNow,
                        style: TextStyle(
                          fontSize: 14,
                          fontWeight: FontWeight.w600,
                          color: p.textMuted,
                        ),
                      ),
                    ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _OnboardingPageView extends StatelessWidget {
  const _OnboardingPageView({required this.page, required this.isDark});

  final _OnboardingPage page;
  final bool isDark;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;

    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 32),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          // Large icon in circle
          Container(
            width: 120,
            height: 120,
            decoration: BoxDecoration(
              color: page.iconBgColor.withValues(alpha: isDark ? 0.3 : 0.1),
              shape: BoxShape.circle,
              border: Border.all(
                color: page.iconBgColor.withValues(alpha: 0.2),
                width: 2,
              ),
            ),
            child: Icon(
              page.icon,
              size: 52,
              color: page.iconBgColor,
            ),
          ),
          const SizedBox(height: 32),

          // Title
          Text(
            page.title,
            textAlign: TextAlign.center,
            style: TextStyle(
              fontSize: 24,
              fontWeight: FontWeight.w800,
              letterSpacing: -0.4,
              color: p.textPrimary,
            ),
          ),
          const SizedBox(height: 8),

          // Subtitle in mint
          Text(
            page.subtitle,
            textAlign: TextAlign.center,
            style: TextStyle(
              fontSize: 15,
              fontWeight: FontWeight.w600,
              letterSpacing: 0.3,
              color: AppColors.primaryLight,
            ),
          ),
          const SizedBox(height: 16),

          // Description
          Text(
            page.description,
            textAlign: TextAlign.center,
            style: TextStyle(
              fontSize: 15,
              height: 1.5,
              color: p.textSecondary,
            ),
          ),
        ],
      ),
    );
  }
}
