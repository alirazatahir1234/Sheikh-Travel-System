import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';
import '../../../shared/widgets/owner_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../dashboard/presentation/widgets/command_dashboard_widgets.dart'
    show showUniversalSearchSheet;
import '../../notifications/presentation/notifications_notifier.dart';
import '../domain/owner_menu_groups.dart';

/// Last tab of owners: everything that is not a tab of its own.
class OwnerMenuScreen extends ConsumerWidget {
  const OwnerMenuScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final session = ref.watch(fleetSessionProvider);
    if (session == null) return const OwnerPage();
    final l10n = context.l10n;
    final unread = ref.watch(unreadNotificationsCountProvider).valueOrNull ?? 0;

    return OwnerPage(
      children: [
        OwnerTitleRow(title: l10n.owMenu),
        const _Search(),
        for (final group in ownerMenuGroups(l10n, session))
          OwnerSection(
            title: group.title,
            children: [
              for (final row in group.rows)
                OwnerRow(
                  title: row.title,
                  icon: row.icon,
                  value: row.links.first.route == '/notifications' && unread > 0
                      ? '$unread'
                      : null,
                  valueTone: OwnerTone.danger,
                  last: row == group.rows.last,
                  onTap: () => _open(context, row),
                ),
            ],
          ),
      ],
    );
  }

  Future<void> _open(BuildContext context, OwnerMenuRow row) async {
    var route = row.links.first.route;
    if (row.links.length > 1) {
      final picked = await showOwnerSheet<String>(
        context,
        title: row.title,
        builder: (context) => OwnerSection(
          children: [
            for (final link in row.links)
              OwnerRow(
                title: link.title,
                sub: link.sub,
                icon: link.icon,
                last: link == row.links.last,
                onTap: () => Navigator.of(context).pop(link.route),
              ),
          ],
        ),
      );
      if (picked == null || !context.mounted) return;
      route = picked;
    }
    // Not go: Back must return to the menu.
    unawaited(context.push(route));
  }
}

/// Looks like the search box; the search itself opens in a sheet.
class _Search extends StatelessWidget {
  const _Search();

  @override
  Widget build(BuildContext context) {
    final color = context.sg.textSecondary;
    return Semantics(
      button: true,
      child: OwnerCard(
        onTap: () => showUniversalSearchSheet(context),
        child: ConstrainedBox(
          constraints: const BoxConstraints(minHeight: 28),
          child: Row(
            children: [
              ExcludeSemantics(
                child: Icon(Icons.search_rounded, size: 22, color: color),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Text(
                  context.l10n.owSearchAll,
                  style: OwnerText.body(context).copyWith(color: color),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
