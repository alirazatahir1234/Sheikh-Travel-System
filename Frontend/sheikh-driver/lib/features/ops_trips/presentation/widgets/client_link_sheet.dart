import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import 'package:share_plus/share_plus.dart';
import '../../../../core/constants/app_theme.dart';
import '../../../../core/errors/error_handler.dart';
import '../../../../core/l10n/l10n.dart';
import '../../../../shared/widgets/sg_ui.dart';
import '../../data/ops_trips_api.dart';
import '../../domain/client_link.dart';

Future<void> showClientLinkSheet(BuildContext context, int tripId) =>
    showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => ClientLinkSheet(tripId: tripId),
    );

/// Create, share, copy and stop the customer's live tracking link.
class ClientLinkSheet extends ConsumerStatefulWidget {
  const ClientLinkSheet({super.key, required this.tripId});
  final int tripId;

  @override
  ConsumerState<ClientLinkSheet> createState() => _ClientLinkSheetState();
}

class _ClientLinkSheetState extends ConsumerState<ClientLinkSheet> {
  static const _hourChoices = [12, 24, 48, 168];

  bool _loading = true;
  bool _busy = false;
  String? _error;
  ClientLink? _link;
  int _hours = 48;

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
      final link =
          await ref.read(opsTripsApiProvider).activeClientLink(widget.tripId);
      if (mounted) setState(() => _link = link);
    } catch (e) {
      if (mounted) setState(() => _error = ErrorHandler.message(e));
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _run(Future<void> Function() action) async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await action();
    } catch (e) {
      if (mounted) setState(() => _error = ErrorHandler.message(e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _create() => _run(() async {
        final link = await ref
            .read(opsTripsApiProvider)
            .createClientLink(widget.tripId, _hours);
        if (mounted) setState(() => _link = link);
      });

  Future<void> _stop(ClientLink link) async {
    final l10n = context.l10n;
    final yes = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(l10n.clientLinkStop),
        content: Text(l10n.clientLinkStopConfirm),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: Text(l10n.cancel),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(ctx, true),
            child: Text(l10n.clientLinkStop),
          ),
        ],
      ),
    );
    if (yes != true || !mounted) return;
    final messenger = ScaffoldMessenger.of(context);
    await _run(() async {
      await ref.read(opsTripsApiProvider).revokeClientLink(link.id);
      if (mounted) setState(() => _link = null);
      messenger.showSnackBar(SnackBar(content: Text(l10n.clientLinkStopped)));
    });
  }

  Future<void> _copy(String url) async {
    final messenger = ScaffoldMessenger.of(context);
    final text = context.l10n.clientLinkCopied;
    await Clipboard.setData(ClipboardData(text: url));
    messenger.showSnackBar(SnackBar(content: Text(text)));
  }

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final p = context.sg;
    final link = _link;
    final url = link?.url;
    return SafeArea(
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(20, 0, 20, 20),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              l10n.clientLinkTitle,
              style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
            ),
            const SizedBox(height: 4),
            Text(l10n.clientLinkHint, style: TextStyle(color: p.textSecondary)),
            const SizedBox(height: 16),
            if (_error != null) ...[
              Text(_error!, style: const TextStyle(color: AppColors.error)),
              const SizedBox(height: 8),
              if (link == null)
                TextButton(
                  onPressed: _busy || _loading ? null : _load,
                  child: Text(l10n.retry),
                ),
            ],
            if (_loading)
              const Padding(
                padding: EdgeInsets.all(24),
                child: Center(child: CircularProgressIndicator()),
              )
            else ...[
              if (link != null) ...[
                if (url != null) ...[
                  Container(
                    padding: const EdgeInsets.all(12),
                    decoration: BoxDecoration(
                      color: p.surface,
                      borderRadius: BorderRadius.circular(AppRadii.md),
                    ),
                    child: SelectableText(url),
                  ),
                  const SizedBox(height: 12),
                  Row(
                    children: [
                      Expanded(
                        child: FilledButton.icon(
                          onPressed: () => SharePlus.instance.share(
                            ShareParams(text: l10n.clientLinkShareText(url)),
                          ),
                          icon: const Icon(Icons.share_outlined, size: 18),
                          label: Text(l10n.clientLinkShare),
                        ),
                      ),
                      const SizedBox(width: 8),
                      Expanded(
                        child: OutlinedButton.icon(
                          onPressed: () => _copy(url),
                          icon: const Icon(Icons.copy_outlined, size: 18),
                          label: Text(l10n.clientLinkCopy),
                        ),
                      ),
                    ],
                  ),
                ] else
                  Text(l10n.clientLinkCannotShow),
                const SizedBox(height: 8),
                Row(
                  children: [
                    Expanded(
                      child: Text(
                        link.expiresAt == null
                            ? ''
                            : l10n.expires(DateFormat('dd MMM, HH:mm')
                                .format(link.expiresAt!.toLocal())),
                        style: TextStyle(fontSize: 12, color: p.textMuted),
                      ),
                    ),
                    TextButton(
                      onPressed: _busy ? null : () => _stop(link),
                      style: TextButton.styleFrom(
                          foregroundColor: AppColors.error),
                      child: Text(l10n.clientLinkStop),
                    ),
                  ],
                ),
                const Divider(height: 28),
              ],
              Text(l10n.clientLinkValidFor,
                  style: const TextStyle(fontWeight: FontWeight.w600)),
              const SizedBox(height: 8),
              Wrap(
                spacing: 8,
                children: [
                  for (final h in _hourChoices)
                    ChoiceChip(
                      label: Text(l10n.clientLinkHours(h)),
                      selected: _hours == h,
                      onSelected: (_) => setState(() => _hours = h),
                    ),
                ],
              ),
              const SizedBox(height: 12),
              if (link == null)
                SgPrimaryButton(
                  label: l10n.clientLinkCreate,
                  loading: _busy,
                  onPressed: _busy ? null : _create,
                )
              else ...[
                OutlinedButton(
                  onPressed: _busy ? null : _create,
                  child: Text(l10n.clientLinkCreateNew),
                ),
                const SizedBox(height: 4),
                Text(
                  l10n.clientLinkReplaces,
                  textAlign: TextAlign.center,
                  style: TextStyle(fontSize: 12, color: p.textMuted),
                ),
              ],
            ],
          ],
        ),
      ),
    );
  }
}
