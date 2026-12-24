import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

class OwnerAlertsScreen extends ConsumerWidget {
  const OwnerAlertsScreen({super.key, this.vehicleId, this.type});

  /// Only this vehicle (from `/alerts?vehicleId=`).
  final int? vehicleId;

  /// Only this alert type (from `/alerts?type=`), as the server names it.
  final String? type;

  @override
  Widget build(BuildContext context, WidgetRef ref) => const Scaffold();
}
