import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../l10n/generated/app_localizations.dart';
import '../../shared/widgets/sg_ui.dart';

/// Shown for an unknown route (for example a stale push deep link).
/// Never shows the requested URI: it can carry internal paths and query data.
class NotFoundScreen extends StatelessWidget {
  const NotFoundScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Scaffold(
      appBar: AppBar(),
      body: SafeArea(
        child: SgEmptyState(
          icon: Icons.explore_off_outlined,
          title: l10n.pageNotFoundTitle,
          subtitle: l10n.pageNotFoundBody,
          actionLabel: l10n.goToDashboard,
          onAction: () => context.go('/dashboard'),
        ),
      ),
    );
  }
}
