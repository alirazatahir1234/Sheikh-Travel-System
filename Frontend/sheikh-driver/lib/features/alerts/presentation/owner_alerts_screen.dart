import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/l10n/l10n.dart';
import '../../../core/l10n/owner_time.dart';
import '../../../shared/widgets/owner_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../../fleet/presentation/fleet_hub_screen.dart'
    show showCompanyFilterSheet;
import '../../fleet/presentation/owner/vehicle_words.dart';
import '../../fleet/presentation/platform_company_filter.dart';
import '../domain/alert_display.dart';
import '../domain/owner_inbox.dart';
import 'owner/inbox_card_view.dart';
import 'owner/inbox_words.dart';
import 'owner_inbox_notifier.dart';

/// Alerts for owners: what needs them ("To do") and what was dealt with
/// ("Done"). The To do cards are the ones Home and the tab badge count.
class OwnerAlertsScreen extends ConsumerStatefulWidget {
  const OwnerAlertsScreen({super.key, this.vehicleId, this.type});

  /// Only this vehicle (from `/alerts?vehicleId=`).
  final int? vehicleId;

  /// Only this alert type (from `/alerts?type=`), as the server names it.
  final String? type;

  @override
  ConsumerState<OwnerAlertsScreen> createState() => _OwnerAlertsScreenState();
}

class _OwnerAlertsScreenState extends ConsumerState<OwnerAlertsScreen> {
  static const _engineShown = 5;

  bool _done = false;

  /// "Show all" was tapped: the filter of the link no longer counts.
  bool _all = false;
  bool _allEngine = false;

  /// Cards being resolved, by key.
  final _busy = <String>{};

  /// Last good Done list, with the company it belongs to: the provider keeps
  /// the old company's list when loading the new one fails.
  (int?, List<InboxCard>)? _lastDone;

  @override
  void didUpdateWidget(OwnerAlertsScreen old) {
    super.didUpdateWidget(old);
    if (old.vehicleId != widget.vehicleId || old.type != widget.type) {
      _all = false;
      _done = false;
    }
  }

  bool get _filtered =>
      !_all && (widget.vehicleId != null || widget.type != null);

  bool _matches(InboxCard c) {
    if (_all) return true;
    final id = widget.vehicleId;
    final type = widget.type;
    return (id == null || c.vehicleIds.contains(id)) &&
        (type == null || _isOfType(c, type));
  }

  Future<void> _refresh() async {
    if (!_done) {
      ref.invalidate(ownerEngineTodayProvider);
      return ref.read(ownerInboxProvider.notifier).refresh();
    }
    ref.invalidate(ownerDoneProvider);
    try {
      await ref.read(ownerDoneProvider.future);
    } catch (_) {
      // The list says so.
    }
  }

  /// Opens [route] and looks again afterwards: the thing may have been dealt
  /// with there.
  Future<void> _open(String route) async {
    final inbox = ref.read(ownerInboxProvider.notifier);
    await context.push(route);
    await inbox.refresh();
  }

  Future<void> _finish(InboxCard card) async {
    // Taken now: the owner may have left this screen when the answer comes.
    final l10n = context.l10n;
    final messenger = ScaffoldMessenger.of(context);
    final inbox = ref.read(ownerInboxProvider.notifier);
    if (card.done == InboxDone.acknowledge) {
      final result = inbox.acknowledge(card);
      messenger
        // At once: a bar that waits for the last one shows a late Undo.
        ..clearSnackBars()
        ..removeCurrentSnackBar()
        ..showSnackBar(
          SnackBar(
            content: Text(l10n.owMarkedDone),
            duration: OwnerInboxNotifier.undoTime,
            persist: false,
            action: SnackBarAction(
              label: l10n.owUndo,
              onPressed: () => inbox.undo(card),
            ),
          ),
        );
      if (await result != DoneResult.failed) return;
    } else {
      final sure = await showOwnerConfirm(
        context,
        title: card.kind == InboxKind.sos
            ? l10n.owSosOverQuestion
            : l10n.owSortedQuestion,
        body: l10n.owMovesToDone,
        yes: l10n.owYesDone,
        no: l10n.owNotYet,
      );
      if (!sure || !mounted) return;
      setState(() => _busy.add(card.key));
      final saved = await inbox.resolve(card);
      if (mounted) setState(() => _busy.remove(card.key));
      if (saved) return;
    }
    if (messenger.mounted) {
      messenger.showSnackBar(SnackBar(content: Text(l10n.owCouldNotSave)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final state = ref.watch(ownerInboxProvider);
    return OwnerPage(
      onRefresh: _refresh,
      children: [
        OwnerTitleRow(
          title: l10n.owAlerts,
          onBack: (ModalRoute.canPopOf(context) ?? false)
              ? () => context.pop()
              : null,
        ),
        if (state.needsCompany)
          OwnerNotice(
            text: l10n.owChooseCompany,
            action: l10n.owChoose,
            onAction: () => showCompanyFilterSheet(context, ref),
          )
        else ...[
          OwnerChoices<bool>(
            choices: [
              OwnerChoice(false, l10n.owToDo),
              OwnerChoice(true, l10n.owDone),
            ],
            selected: _done,
            onPick: (done) => setState(() {
              _done = done;
              _lastDone = null;
            }),
          ),
          ..._done ? _doneList(l10n) : _toDoList(l10n, state),
          ..._links(l10n),
        ],
      ],
    );
  }

  List<Widget> _toDoList(AppLocalizations l10n, OwnerInboxState state) {
    final inbox = ref.read(ownerInboxProvider.notifier);
    final cards = state.cards.where(_matches).toList();
    // Only when every part was checked.
    final nothing = cards.isEmpty && !state.loading && state.failed.isEmpty;
    return [
      if (_filtered) _filterNotice(l10n, showAll: !nothing),
      if (state.failed.isNotEmpty)
        OwnerNotice(
          text: l10n.owCouldNotCheck(inboxSourceNames(l10n, state.failed)),
          action: l10n.owTryAgain,
          onAction: _refresh,
        ),
      if (state.loading) const OwnerSkeleton(),
      for (final c in cards)
        InboxCardView(
          key: ValueKey(c.key),
          card: c,
          onOpen: _open,
          onDone: inbox.canFinish(c) ? () => _finish(c) : null,
          busy: _busy.contains(c.key),
        ),
      if (nothing) _empty(l10n, l10n.owNothingToDo),
      if (state.more) Text(l10n.owMoreAlerts, style: OwnerText.sub(context)),
      if (!state.loading && (_all || widget.type == null)) ..._engine(l10n),
    ];
  }

  /// Engine on and off today. Nothing to do about it, so it is not counted.
  List<Widget> _engine(AppLocalizations l10n) {
    final today = ref.watch(ownerEngineTodayProvider);
    // Not `valueOrNull`: right after a company switch that is still the old
    // company's list.
    if (today is! AsyncData<List<InboxCard>>) return const [];
    final cards = today.value.where(_matches).toList();
    if (cards.isEmpty) return const [];
    final canSeeTimes = ref.watch(fleetSessionProvider)?.hasPermission(
              FleetPermissions.gpsView,
            ) ??
        false;
    return [
      Padding(
        padding: const EdgeInsets.only(top: 8),
        child: Semantics(
          header: true,
          child: Text(l10n.owAlsoToday, style: OwnerText.head(context)),
        ),
      ),
      for (final c in _allEngine ? cards : cards.take(_engineShown))
        InboxCardView(
          key: ValueKey(c.key),
          card: c,
          onOpen: _open,
          buttons: canSeeTimes,
        ),
      if (!_allEngine && cards.length > _engineShown)
        OwnerButton(
          label: l10n.owShowAll,
          kind: OwnerButtonKind.outline,
          onPressed: () => setState(() => _allEngine = true),
        ),
    ];
  }

  List<Widget> _doneList(AppLocalizations l10n) {
    final async = ref.watch(ownerDoneProvider);
    final company = ref.watch(platformCompanyFilterProvider);
    if (async is AsyncData<List<InboxCard>> && !async.isLoading) {
      _lastDone = (company, async.value);
    }
    final rows = _lastDone?.$1 == company ? _lastDone?.$2 : null;
    final cards = rows?.where(_matches).toList();
    final failed = async.hasError && !async.isLoading;
    final nothing = cards != null && cards.isEmpty && !failed;
    return [
      if (_filtered) _filterNotice(l10n, showAll: !nothing),
      if (failed)
        OwnerNotice(
          text: l10n.owCouldNotLoad,
          action: l10n.owTryAgain,
          onAction: _refresh,
        ),
      if (cards == null && !failed) const OwnerSkeleton(),
      for (final c in cards ?? const <InboxCard>[])
        InboxCardView(
          key: ValueKey(c.key),
          card: c,
          onOpen: _open,
          buttons: false,
        ),
      if (nothing) _empty(l10n, l10n.owNothingHereYet),
    ];
  }

  List<Widget> _links(AppLocalizations l10n) {
    final session = ref.watch(fleetSessionProvider);
    final sos = session?.hasPermission(FleetPermissions.gpsAlertView) ?? false;
    final driving =
        session?.hasPermission(FleetPermissions.vehicleView) ?? false;
    if (!sos && !driving) return const [];
    return [
      OwnerSection(
        children: [
          if (sos)
            OwnerRow(
              title: l10n.owAllSosCalls,
              icon: Icons.sos_rounded,
              onTap: () => _open('/alerts/sos'),
              last: !driving,
            ),
          if (driving)
            OwnerRow(
              title: l10n.owDrivingEvents,
              icon: Icons.speed_rounded,
              onTap: () => _open('/alerts/anomalies'),
              last: true,
            ),
        ],
      ),
    ];
  }

  void _showAll() => setState(() => _all = true);

  Widget _empty(AppLocalizations l10n, String text) => OwnerEmpty(
        text: text,
        action: _filtered ? l10n.owShowAll : null,
        onAction: _showAll,
      );

  /// [showAll] is false when the empty text below has that button.
  Widget _filterNotice(AppLocalizations l10n, {required bool showAll}) {
    final id = widget.vehicleId;
    final plate = id == null
        ? null
        : ref.watch(
            fleetHubProvider.select(
              (hub) => hub.valueOrNull?.locations
                  .where((v) => v.vehicleId == id)
                  .map(vehiclePlate)
                  .firstOrNull,
            ),
          );
    final type = widget.type;
    final name = joinParts(
      l10n,
      [plate, if (type != null) _typeName(l10n, type)],
    );
    return OwnerNotice(
      tone: OwnerTone.quiet,
      icon: Icons.filter_alt_outlined,
      text: name.isEmpty ? l10n.owShowingSome : l10n.owShowingOnly(name),
      action: showAll ? l10n.owShowAll : null,
      onAction: _showAll,
    );
  }
}

/// Whether [c] is about alert type [raw]. A type owners never get here finds
/// nothing.
bool _isOfType(InboxCard c, String raw) {
  final type = normalizeAlertEventType(raw);
  return switch (type) {
    'sos' => c.kind == InboxKind.sos,
    'vehicle_offline' || 'gps_lost' => c.kind == InboxKind.noSignal,
    'speed_exceeded' => c.kind == InboxKind.tooFast,
    // A theft card stands for the power cut or tow that raised it.
    'power_cut' => c.kind == InboxKind.powerCut || c.kind == InboxKind.theft,
    'tow' || 'towing' => c.kind == InboxKind.tow || c.kind == InboxKind.theft,
    _ => c.type == type,
  };
}

/// Null for types without a plain name.
String? _typeName(AppLocalizations l10n, String raw) =>
    switch (normalizeAlertEventType(raw)) {
      'sos' => l10n.owSourceSos,
      'vehicle_offline' || 'gps_lost' => l10n.owNoSignal,
      'speed_exceeded' => l10n.owTooFastPlain,
      'power_cut' => l10n.owTypePowerCut,
      'tow' || 'towing' => l10n.owTypeTow,
      'low_battery' => l10n.owTypeLowBattery,
      _ => null,
    };
