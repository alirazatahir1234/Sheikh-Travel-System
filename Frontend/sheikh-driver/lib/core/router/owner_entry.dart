import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../features/auth/data/auth_repository.dart';
import '../../shared/widgets/sg_brand_loader.dart';

/// One path, two screens: owners get the simple one, every other role keeps
/// the screen it knows.
class OwnerEntry extends ConsumerWidget {
  const OwnerEntry({super.key, required this.owner, required this.others});

  final Widget owner;
  final Widget others;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final isOwner = ref.watch(
      fleetSessionProvider.select((s) => s?.isOwnerTracking),
    );
    // Signed out, the router is about to leave: start no screen's requests.
    if (isOwner == null) {
      return const Scaffold(body: Center(child: SgBrandLoader()));
    }
    return isOwner ? owner : others;
  }
}
