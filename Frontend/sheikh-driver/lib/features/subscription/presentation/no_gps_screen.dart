import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/constants/app_theme.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/presentation/sign_out_warning.dart';

/// Shown to a company that bought TravelNexus or Cargo without GPS & Fleet:
/// says so once, instead of a dashboard on which every call is refused.
class NoGpsScreen extends ConsumerStatefulWidget {
  const NoGpsScreen({super.key});

  @override
  ConsumerState<NoGpsScreen> createState() => _NoGpsScreenState();
}

class _NoGpsScreenState extends ConsumerState<NoGpsScreen> {
  bool _checking = false;
  bool _signingOut = false;
  String? _note;

  /// Reads the company's modules again. The router leaves this screen by
  /// itself once the company has GPS & Fleet.
  Future<void> _checkAgain() async {
    setState(() {
      _checking = true;
      _note = null;
    });
    final answered =
        await ref.read(authRepositoryProvider).refreshCompanyContext();
    if (!mounted) return;
    final l10n = AppLocalizations.of(context);
    setState(() {
      _checking = false;
      _note = answered ? l10n.noGpsStill : l10n.couldNotReachServerCheckYour;
    });
  }

  Future<void> _signOut() async {
    if (!await confirmSignOutIfUnsynced(context) || !mounted) return;
    setState(() => _signingOut = true);
    try {
      await ref.read(authRepositoryProvider).logout();
    } finally {
      if (mounted) setState(() => _signingOut = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final products =
        ref.watch(fleetSessionProvider)?.companyContext?.productNames ??
            const <String>[];

    return Scaffold(
      backgroundColor: context.sg.surface,
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: Column(
              children: [
                Icon(
                  Icons.location_off_outlined,
                  size: 56,
                  color: context.sg.textSecondary,
                ),
                const SizedBox(height: 16),
                Text(
                  l10n.noGpsTitle,
                  textAlign: TextAlign.center,
                  style: TextStyle(
                    fontSize: 22,
                    fontWeight: FontWeight.w800,
                    color: context.sg.textPrimary,
                  ),
                ),
                const SizedBox(height: 8),
                Text(
                  l10n.noGpsBody(products.join(' + ')),
                  textAlign: TextAlign.center,
                  style:
                      TextStyle(color: context.sg.textSecondary, height: 1.4),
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
                SizedBox(
                  width: double.infinity,
                  child: FilledButton(
                    key: const Key('no-gps-check-again'),
                    onPressed: _checking || _signingOut ? null : _checkAgain,
                    child: Text(l10n.checkAgain),
                  ),
                ),
                const SizedBox(height: 4),
                TextButton(
                  key: const Key('no-gps-sign-out'),
                  onPressed: _checking || _signingOut ? null : _signOut,
                  child: Text(l10n.signOut),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
