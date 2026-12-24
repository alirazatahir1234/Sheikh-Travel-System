import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

class OwnerMapScreen extends ConsumerWidget {
  const OwnerMapScreen({super.key, this.vehicleId});

  /// Vehicle to select (from `/fleet/map?vehicleId=`).
  final int? vehicleId;

  @override
  Widget build(BuildContext context, WidgetRef ref) => const Scaffold();
}
