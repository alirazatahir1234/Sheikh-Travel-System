import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/subscription/company_account_pause.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/presentation/sign_out_warning.dart';

/// Shown when the API answers HTTP 402 "company account paused". Trips and
/// bookings are unavailable; location sharing and SOS keep working, because
/// safety is never switched off by a billing state.
class AccountPausedScreen extends ConsumerStatefulWidget {
  const AccountPausedScreen({super.key});

  @override
  ConsumerState<AccountPausedScreen> createState() =>
      _AccountPausedScreenState();
}

class _AccountPausedScreenState extends ConsumerState<AccountPausedScreen> {
  bool _checking = false;
  bool _signingOut = false;
  String? _note;

  /// Asks the API whether the company may be used again. `/me/entitlements`
  /// always answers, also while paused, so this cannot loop on a 402.
  Future<void> _checkAgain() async {
    setState(() {
      _checking = true;
      _note = null;
    });
    try {
      final response = await ref
          .read(dioProvider)
          .get<Map<String, dynamic>>(ApiEndpoints.myEntitlements);
      final data = response.data?['data'];
      final access = data is Map ? data['accessLevel']?.toString() : null;
      if (access == 'Full' || access == 'ReadOnly') {
        ref.read(companyAccountPauseProvider).resume();
        return;
      }
      if (mounted) setState(() => _note = 'The account is still paused.');
    } on DioException {
      if (mounted) {
        setState(() => _note = 'Could not check right now. Try again shortly.');
      }
    } finally {
      if (mounted) setState(() => _checking = false);
    }
  }

  Future<void> _signOut() async {
    // Sign-out deletes unsynced work; paused drivers keep queueing GPS.
    if (!await confirmSignOutIfUnsynced(context) || !mounted) return;
    setState(() => _signingOut = true);
    try {
      ref.read(companyAccountPauseProvider).resume();
      await ref.read(authRepositoryProvider).logout();
    } finally {
      if (mounted) setState(() => _signingOut = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final isDriver = ref.watch(fleetSessionProvider)?.isDriverSession ?? false;

    return Scaffold(
      backgroundColor: context.sg.surface,
      body: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              const Icon(
                Icons.pause_circle_outline,
                size: 56,
                color: AppColors.warning,
              ),
              const SizedBox(height: 16),
              Text(
                'Company account paused',
                textAlign: TextAlign.center,
                style: TextStyle(
                  fontSize: 22,
                  fontWeight: FontWeight.w800,
                  color: context.sg.textPrimary,
                ),
              ),
              const SizedBox(height: 8),
              Text(
                'Trips and bookings are unavailable. Location sharing '
                'continues for safety. Please contact your fleet manager.',
                textAlign: TextAlign.center,
                style: TextStyle(color: context.sg.textSecondary, height: 1.4),
              ),
              if (_note != null) ...[
                const SizedBox(height: 12),
                Text(
                  _note!,
                  textAlign: TextAlign.center,
                  style: TextStyle(color: context.sg.textSecondary),
                ),
              ],
              const SizedBox(height: 28),
              if (isDriver) ...[
                SizedBox(
                  width: double.infinity,
                  child: FilledButton.icon(
                    key: const Key('account-paused-sos'),
                    style: FilledButton.styleFrom(
                      backgroundColor: AppColors.error,
                      foregroundColor: Colors.white,
                    ),
                    onPressed: () => context.push('/sos'),
                    icon: const Icon(Icons.sos),
                    label: const Text('SOS'),
                  ),
                ),
                const SizedBox(height: 12),
              ],
              SizedBox(
                width: double.infinity,
                child: FilledButton(
                  key: const Key('account-paused-retry'),
                  onPressed: _checking ? null : _checkAgain,
                  child: Text(_checking ? 'Checking…' : 'Check again'),
                ),
              ),
              const SizedBox(height: 4),
              TextButton(
                key: const Key('account-paused-sign-out'),
                onPressed: _checking || _signingOut ? null : _signOut,
                child: const Text('Sign out'),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
