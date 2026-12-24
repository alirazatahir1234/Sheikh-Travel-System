import 'package:flutter/material.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_fit_text.dart';
import '../../../shared/widgets/sg_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/config/app_config.dart';
import '../../../core/security/security_block_screen.dart';
import '../../../core/l10n/l10n.dart';

class SecurityStatusScreen extends ConsumerWidget {
  const SecurityStatusScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(deviceIntegrityProvider);

    return Scaffold(
      appBar: AppBar(title: Text(context.l10n.securityStatus)),
      body: async.when(
        loading: () => const Center(child: SgBrandLoader()),
        error: (e, _) => SgErrorView(message: ErrorHandler.message(e)),
        data: (r) => ListView(
          padding: const EdgeInsets.all(16),
          children: [
            _StatusCard(
              ok: !r.hasBlockingIssue,
              title: r.hasBlockingIssue
                  ? context.l10n.blockedOnThisDevice
                  : context.l10n.deviceOk,
              subtitle: r.hasBlockingIssue
                  ? context.l10n.productionPolicyPreventsUseUntilIssues
                  : context.l10n.integrityChecksPassedForCurrentPolicy,
            ),
            const SizedBox(height: 12),
            _FlagTile(context.l10n.emulatorSimulator, r.isEmulator),
            _FlagTile(context.l10n.rootedAndroid, r.isRooted),
            _FlagTile(context.l10n.jailbrokenIos, r.isJailbroken),
            _FlagTile(context.l10n.tamperSignals, r.isTampered),
            _FlagTile(context.l10n.tlsPinningConfigured, r.pinningConfigured,
                invert: true),
            const SizedBox(height: 16),
            Text(context.l10n.device,
                style:
                    const TextStyle(fontWeight: FontWeight.w700, fontSize: 15)),
            const SizedBox(height: 8),
            _Info(context.l10n.platform, r.platform),
            _Info(context.l10n.model, r.model),
            _Info('OS', r.osVersion),
            _Info(context.l10n.appSection, r.appVersion),
            _Info(context.l10n.package, r.packageName),
            _Info(context.l10n.installer, r.installerStore ?? '—'),
            _Info(context.l10n.deviceId, r.deviceId),
            _Info(context.l10n.environment2, AppConfig.environment.name),
            if (r.issues.isNotEmpty) ...[
              const SizedBox(height: 16),
              Text(context.l10n.findings,
                  style: const TextStyle(
                      fontWeight: FontWeight.w700, fontSize: 15)),
              const SizedBox(height: 8),
              ...r.issues.map(
                (i) => ListTile(
                  dense: true,
                  leading:
                      const Icon(Icons.warning_amber, color: AppColors.warning),
                  title: Text(i, style: const TextStyle(fontSize: 13)),
                ),
              ),
            ],
            const SizedBox(height: 16),
            FilledButton.icon(
              onPressed: () => ref.invalidate(deviceIntegrityProvider),
              icon: const Icon(Icons.refresh),
              label: Text(context.l10n.reRunChecks),
            ),
          ],
        ),
      ),
    );
  }
}

class _StatusCard extends StatelessWidget {
  const _StatusCard({
    required this.ok,
    required this.title,
    required this.subtitle,
  });
  final bool ok;
  final String title;
  final String subtitle;

  @override
  Widget build(BuildContext context) {
    final color = ok ? AppColors.success : context.sg.danger;
    return Card(
      color: color.withValues(alpha: 0.08),
      child: ListTile(
        leading: Icon(ok ? Icons.verified_user : Icons.gpp_bad, color: color),
        title: Text(title,
            style: TextStyle(fontWeight: FontWeight.w700, color: color)),
        subtitle: Text(subtitle),
      ),
    );
  }
}

class _FlagTile extends StatelessWidget {
  const _FlagTile(this.label, this.flag, {this.invert = false});
  final String label;
  final bool flag;
  final bool invert;

  @override
  Widget build(BuildContext context) {
    final bad = invert ? !flag : flag;
    return ListTile(
      dense: true,
      title: Text(label),
      trailing: Icon(
        bad ? Icons.cancel : Icons.check_circle,
        color: bad ? context.sg.danger : AppColors.success,
      ),
    );
  }
}

class _Info extends StatelessWidget {
  const _Info(this.label, this.value);
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 4),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 100,
            child: SgFitText(
              child: Text(label,
                  style:
                      TextStyle(color: context.sg.textSecondary, fontSize: 13)),
            ),
          ),
          Expanded(
            child: Text(value,
                style:
                    const TextStyle(fontWeight: FontWeight.w600, fontSize: 13)),
          ),
        ],
      ),
    );
  }
}
