import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../data/operator_insights_api.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';

List<String> get _prompts => [
      L10n.current.showAllVehiclesOfflineMoreThan,
      L10n.current.showOverspeedVehiclesRightNow,
      L10n.current.summarizeTodaySGpsAlerts,
      L10n.current.whichVehiclesHaveLowBattery,
      L10n.current.listGeofenceViolationsToday,
    ];

class OperatorAiScreen extends ConsumerStatefulWidget {
  const OperatorAiScreen({super.key});

  @override
  ConsumerState<OperatorAiScreen> createState() => _OperatorAiScreenState();
}

class _OperatorAiScreenState extends ConsumerState<OperatorAiScreen> {
  OperatorInsightResult? _result;
  bool _loading = false;
  String? _error;

  Future<void> _run(String query) async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final r = await ref.read(operatorInsightsApiProvider).fetch(query);
      if (mounted) setState(() => _result = r);
    } catch (e) {
      if (mounted) setState(() => _error = ErrorHandler.message(e));
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: Text(context.l10n.aiInsights)),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          Text(
            context.l10n.scopedFleetQueriesRunOnServer,
            style: TextStyle(color: context.sg.textSecondary),
          ),
          const SizedBox(height: 16),
          ..._prompts.map(
            (p) => Card(
              child: ListTile(
                leading: const Icon(Icons.auto_awesome_outlined),
                title: Text(p),
                trailing: const Icon(Icons.chevron_right),
                onTap: () => _run(p),
              ),
            ),
          ),
          const SizedBox(height: 8),
          OutlinedButton.icon(
            onPressed: () => context.push('/ai'),
            icon: const Icon(Icons.chat_outlined),
            label: Text(context.l10n.openAiCopilot),
          ),
          if (_loading) ...[
            const SizedBox(height: 24),
            const Center(child: SgBrandLoader()),
          ],
          if (_error != null) ...[
            const SizedBox(height: 16),
            Text(_error!, style: const TextStyle(color: AppColors.error)),
          ],
          if (_result != null) ...[
            const SizedBox(height: 20),
            SgSectionTitle(_result!.title),
            const SizedBox(height: 8),
            SgCard(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(_result!.summary),
                  if (_result!.bullets.isNotEmpty) ...[
                    const SizedBox(height: 12),
                    for (final b in _result!.bullets)
                      Padding(
                        padding: const EdgeInsets.only(bottom: 4),
                        child: Text('• $b'),
                      ),
                  ],
                ],
              ),
            ),
          ],
        ],
      ),
    );
  }
}
