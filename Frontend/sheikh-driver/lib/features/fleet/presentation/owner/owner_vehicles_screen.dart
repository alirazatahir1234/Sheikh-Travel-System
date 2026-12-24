import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../domain/vehicle_group.dart';

class OwnerVehiclesScreen extends ConsumerWidget {
  const OwnerVehiclesScreen({super.key, this.group});

  /// Group to open with (from `/fleet?status=`); null shows all.
  final VehicleGroup? group;

  @override
  Widget build(BuildContext context, WidgetRef ref) => const Scaffold();
}
