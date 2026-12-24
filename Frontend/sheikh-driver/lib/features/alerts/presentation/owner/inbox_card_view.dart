import 'package:flutter/material.dart';

import '../../../../core/l10n/l10n.dart';
import '../../../../core/l10n/owner_time.dart';
import '../../../../shared/widgets/open_location.dart';
import '../../../../shared/widgets/owner_ui.dart';
import '../../domain/owner_inbox.dart';
import 'inbox_words.dart';

/// One card on the Alerts screen: what happened, one helpful button, "Done".
class InboxCardView extends StatelessWidget {
  const InboxCardView({
    super.key,
    required this.card,
    required this.onOpen,
    this.onDone,
    this.busy = false,
    this.buttons = true,
  });

  final InboxCard card;

  /// Opens another screen of the app.
  final ValueChanged<String> onOpen;

  /// Null when this account may not close it, or when it closes by itself.
  final VoidCallback? onDone;

  /// "Done" is being saved.
  final bool busy;

  /// False for things already dealt with.
  final bool buttons;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final words = InboxWords.of(l10n, card);
    final actions = buttons ? _actions(context, words) : const <Widget>[];
    final single = card.kind != InboxKind.engine && card.alertIds.length == 1;
    final several = card.kind != InboxKind.engine && card.events.length > 1;
    return OwnerCard(
      padding: const EdgeInsets.all(14),
      onTap: single
          ? () => onOpen('/alerts/${card.alertIds.first}')
          : several
              ? () => _pickOne(context, words.title)
              : null,
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          OwnerWell(icon: words.icon, tone: words.tone),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(words.title, style: OwnerText.head(context)),
                if (words.sub.isNotEmpty)
                  Text(words.sub, style: OwnerText.sub(context)),
                if (card.kind == InboxKind.noSignal)
                  Text(l10n.owClosesItself, style: OwnerText.sub(context)),
                if (actions.isNotEmpty) ...[
                  const SizedBox(height: 10),
                  Wrap(spacing: 8, runSpacing: 8, children: actions),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }

  /// Which of the alerts in this card? Each has its own page.
  Future<void> _pickOne(BuildContext context, String title) async {
    final l10n = context.l10n;
    final id = await showOwnerSheet<int>(
      context,
      title: title,
      builder: (context) => OwnerSection(
        children: [
          for (final e in card.events)
            OwnerRow(
              title:
                  TimeOfDay.fromDateTime(e.timestamp.toLocal()).format(context),
              sub: joinParts(l10n, [
                agoText(l10n, e.timestamp),
                if (card.kind == InboxKind.tooFast && e.speed > 0)
                  l10n.owSpeed(e.speed.round().toString()),
                e.geofenceName,
              ]),
              last: e == card.events.last,
              onTap: () => Navigator.of(context).pop(e.id),
            ),
        ],
      ),
    );
    if (id != null) onOpen('/alerts/$id');
  }

  List<Widget> _actions(BuildContext context, InboxWords words) {
    final l10n = context.l10n;
    final id = card.vehicleId;
    final sos = card.kind == InboxKind.sos;
    final lat = card.latitude;
    final lng = card.longitude;

    OwnerButton open(String label, String route) => OwnerButton(
          label: label,
          kind: OwnerButtonKind.soft,
          onPressed: () => onOpen(route),
        );

    if (card.kind == InboxKind.engine) {
      return [
        if (id != null)
          open(l10n.owSeeTimes, '/fleet/vehicles/$id/history?preset=today'),
      ];
    }
    return [
      ...switch (words.action) {
        InboxAction.call => [
            OwnerButton(
              label: words.actionLabel,
              icon: Icons.call_rounded,
              kind: sos ? OwnerButtonKind.danger : OwnerButtonKind.soft,
              onPressed: () => ownerCall(context, card.driverPhone),
            ),
            if (sos && id != null)
              open(l10n.owSeeVehicle, '/fleet/vehicles/$id'),
          ],
        InboxAction.vehicle => [
            open(words.actionLabel, '/fleet/vehicles/$id'),
          ],
        InboxAction.silentVehicles => [
            open(words.actionLabel, '/fleet?status=offline'),
          ],
        InboxAction.service => [open(words.actionLabel, '/fleet/maintenance')],
        InboxAction.papers => [open(words.actionLabel, '/documents')],
        InboxAction.security => [open(words.actionLabel, '/guardian-ai')],
        InboxAction.none => const <Widget>[],
      },
      // No vehicle page to open, but the phone sent where it was.
      if (sos && id == null && lat != null && lng != null)
        OwnerButton(
          label: l10n.owSeeOnMap,
          icon: Icons.place_outlined,
          kind: OwnerButtonKind.soft,
          onPressed: () => openLocation(context, lat, lng),
        ),
      if (onDone != null)
        OwnerButton(
          label: l10n.owDone,
          kind: OwnerButtonKind.outline,
          busy: busy,
          onPressed: onDone,
        ),
    ];
  }
}
