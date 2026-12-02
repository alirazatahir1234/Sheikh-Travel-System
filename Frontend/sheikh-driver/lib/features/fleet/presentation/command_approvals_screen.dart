import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/time/tenant_time.dart';
import '../../../shared/widgets/sg_brand_loader.dart';
import '../../auth/data/auth_repository.dart';
import '../data/fleet_api.dart';
import '../domain/fleet_models.dart';

/// Command approvals inbox (design page 9): commands waiting for a second
/// person. The requester's own requests can be rejected but not approved.
class CommandApprovalsScreen extends ConsumerStatefulWidget {
  const CommandApprovalsScreen({super.key});

  @override
  ConsumerState<CommandApprovalsScreen> createState() =>
      _CommandApprovalsScreenState();
}

class _CommandApprovalsScreenState
    extends ConsumerState<CommandApprovalsScreen> {
  bool _loading = true;
  String? _error;
  List<CommandActivityItem> _items = const [];
  final Set<int> _busy = {};

  @override
  void initState() {
    super.initState();
    unawaited(_load());
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final items = await ref
          .read(fleetApiProvider)
          .getCommandActivity(status: 'PendingApproval');
      if (!mounted) return;
      setState(() {
        _items = items;
        _loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _loading = false;
        _error = ErrorHandler.message(e);
      });
    }
  }

  Future<void> _decide(CommandActivityItem item, bool approve) async {
    final note = await showDialog<String>(
      context: context,
      builder: (_) => _DecisionDialog(item: item, approve: approve),
    );
    if (note == null || !mounted) return;
    setState(() => _busy.add(item.id));
    try {
      await ref.read(fleetApiProvider).approveDeviceCommand(
            commandId: item.id,
            approve: approve,
            note: note.isEmpty ? null : note,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            approve
                ? '${item.label} approved for ${item.vehicleLabel}'
                : '${item.label} rejected',
          ),
        ),
      );
      await _load();
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(ErrorHandler.message(e))),
      );
    } finally {
      if (mounted) setState(() => _busy.remove(item.id));
    }
  }

  @override
  Widget build(BuildContext context) {
    final session = ref.watch(fleetSessionProvider);
    final canApprove = session?.canApproveGpsCommands ?? false;

    return Scaffold(
      backgroundColor: const Color(0xFFF2F7F6),
      appBar: AppBar(
        title: const Text('Command approvals'),
        backgroundColor: AppColors.primary,
        foregroundColor: Colors.white,
        actions: [
          if (canApprove)
            IconButton(
              tooltip: 'Refresh',
              onPressed: _loading ? null : _load,
              icon: const Icon(Icons.refresh),
            ),
        ],
      ),
      body: !canApprove
          ? const _Message('You cannot approve device commands.')
          : _loading
              ? const Center(child: SgBrandLoader())
              : _error != null
                  ? _Message(_error!)
                  : RefreshIndicator(
                      color: AppColors.primary,
                      onRefresh: _load,
                      child: _items.isEmpty
                          ? ListView(
                              children: const [
                                SizedBox(height: 120),
                                _Message('Nothing is waiting for approval.'),
                              ],
                            )
                          : ListView.separated(
                              padding: const EdgeInsets.all(16),
                              itemCount: _items.length,
                              separatorBuilder: (_, __) =>
                                  const SizedBox(height: 10),
                              itemBuilder: (_, i) {
                                final item = _items[i];
                                return _ApprovalCard(
                                  item: item,
                                  own: session != null &&
                                      item.requestedByUser(session.userId),
                                  busy: _busy.contains(item.id),
                                  onApprove: () => _decide(item, true),
                                  onReject: () => _decide(item, false),
                                );
                              },
                            ),
                    ),
    );
  }
}

class _Message extends StatelessWidget {
  const _Message(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Text(text, textAlign: TextAlign.center),
        ),
      );
}

class _ApprovalCard extends StatelessWidget {
  const _ApprovalCard({
    required this.item,
    required this.own,
    required this.busy,
    required this.onApprove,
    required this.onReject,
  });

  final CommandActivityItem item;
  final bool own;
  final bool busy;
  final VoidCallback onApprove;
  final VoidCallback onReject;

  String _when(DateTime dt) {
    final local = TenantTime.inZone(dt);
    String two(int v) => v.toString().padLeft(2, '0');
    return '${two(local.day)}/${two(local.month)} '
        '${two(local.hour)}:${two(local.minute)}';
  }

  @override
  Widget build(BuildContext context) {
    final reason = [
      if ((item.reason ?? '').trim().isNotEmpty) item.reason!.trim(),
      if ((item.note ?? '').trim().isNotEmpty) item.note!.trim(),
    ].join(' · ');
    final requester = item.requestedByName?.trim().isNotEmpty == true
        ? item.requestedByName!
        : (item.source == 'automation' || item.source == 'schedule'
            ? 'Automation'
            : 'Someone');

    return Container(
      key: ValueKey('approval-${item.id}'),
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: Colors.white,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(
          color: item.isCritical
              ? const Color(0xFFFCA5A5)
              : const Color(0xFFE2E8F0),
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  '${item.label} · ${item.vehicleLabel}',
                  style: const TextStyle(
                    fontSize: 15,
                    fontWeight: FontWeight.w800,
                    color: Color(0xFF172033),
                  ),
                ),
              ),
              if (item.isCritical)
                Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                  decoration: BoxDecoration(
                    color: const Color(0xFFFEE2E2),
                    borderRadius: BorderRadius.circular(999),
                  ),
                  child: const Text(
                    'Critical',
                    style: TextStyle(
                      fontSize: 11,
                      fontWeight: FontWeight.w700,
                      color: Color(0xFFDC2626),
                    ),
                  ),
                ),
            ],
          ),
          const SizedBox(height: 6),
          Text(
            'Asked by $requester · ${_when(item.requestedAt)}',
            style: const TextStyle(fontSize: 12.5, color: Color(0xFF64748B)),
          ),
          if (reason.isNotEmpty) ...[
            const SizedBox(height: 4),
            Text(reason, style: const TextStyle(fontSize: 13)),
          ],
          if (item.expiresAt != null) ...[
            const SizedBox(height: 4),
            Text(
              'Expires ${_when(item.expiresAt!)}',
              style: const TextStyle(fontSize: 12, color: Color(0xFF64748B)),
            ),
          ],
          if (own) ...[
            const SizedBox(height: 6),
            const Text(
              'You asked for this one, so another person must approve it.',
              style: TextStyle(fontSize: 12, color: Color(0xFFD97706)),
            ),
          ],
          const SizedBox(height: 10),
          Row(
            mainAxisAlignment: MainAxisAlignment.end,
            children: [
              TextButton(
                key: ValueKey('reject-${item.id}'),
                onPressed: busy ? null : onReject,
                child: const Text('Reject'),
              ),
              const SizedBox(width: 8),
              FilledButton(
                key: ValueKey('approve-${item.id}'),
                onPressed: busy || own ? null : onApprove,
                child: const Text('Approve'),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

/// Returns the note ('' when left empty), or null when the person backed out.
class _DecisionDialog extends StatefulWidget {
  const _DecisionDialog({required this.item, required this.approve});

  final CommandActivityItem item;
  final bool approve;

  @override
  State<_DecisionDialog> createState() => _DecisionDialogState();
}

class _DecisionDialogState extends State<_DecisionDialog> {
  final _note = TextEditingController();

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final verb = widget.approve ? 'Approve' : 'Reject';
    return AlertDialog(
      title: Text('$verb ${widget.item.label}?'),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            widget.approve
                ? 'It is sent to ${widget.item.vehicleLabel}. A moving vehicle '
                    'is armed and gets it once it is slow enough.'
                : 'The request for ${widget.item.vehicleLabel} is closed.',
          ),
          const SizedBox(height: 10),
          TextField(
            key: const ValueKey('decision-note'),
            controller: _note,
            maxLength: 500,
            decoration: const InputDecoration(labelText: 'Note (optional)'),
          ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const ValueKey('decision-confirm'),
          onPressed: () => Navigator.pop(context, _note.text.trim()),
          child: Text(verb),
        ),
      ],
    );
  }
}
