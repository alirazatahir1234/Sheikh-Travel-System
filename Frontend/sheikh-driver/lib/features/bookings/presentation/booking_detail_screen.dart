import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../data/bookings_api.dart';
import 'bookings_notifier.dart';
import 'dispatch_pickers.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';

class BookingDetailScreen extends ConsumerWidget {
  const BookingDetailScreen({super.key, required this.bookingId});
  final int bookingId;

  Future<void> _assignDriver(BuildContext context, WidgetRef ref) async {
    final driverId = await pickDriverId(
      context,
      ref,
      pickerContext: AssignPickerContext.booking,
    );
    if (driverId == null) return;
    try {
      await ref.read(bookingsApiProvider).assignDriver(bookingId, driverId);
      ref.invalidate(bookingDetailProvider(bookingId));
      unawaited(ref.read(bookingsProvider.notifier).refresh());
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.l10n.driverAssigned)),
        );
      }
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(ErrorHandler.message(e))));
      }
    }
  }

  Future<void> _assignVehicle(BuildContext context, WidgetRef ref) async {
    final vehicleId = await pickVehicleId(
      context,
      ref,
      pickerContext: AssignPickerContext.booking,
    );
    if (vehicleId == null) return;
    try {
      await ref.read(bookingsApiProvider).assignVehicle(bookingId, vehicleId);
      ref.invalidate(bookingDetailProvider(bookingId));
      unawaited(ref.read(bookingsProvider.notifier).refresh());
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.l10n.vehicleAssigned)),
        );
      }
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(ErrorHandler.message(e))));
      }
    }
  }

  Future<void> _createTrip(BuildContext context, WidgetRef ref) async {
    try {
      final tripId =
          await ref.read(bookingsApiProvider).createTripFromBooking(bookingId);
      if (!context.mounted) return;
      if (tripId > 0) {
        unawaited(context.push('/trips/$tripId'));
      } else {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.l10n.tripCreated)),
        );
      }
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(ErrorHandler.message(e))));
      }
    }
  }

  Future<void> _confirm(BuildContext context, WidgetRef ref) async {
    try {
      await ref.read(bookingsApiProvider).updateStatus(bookingId, 'Confirmed');
      ref.invalidate(bookingDetailProvider(bookingId));
      unawaited(ref.read(bookingsProvider.notifier).refresh());
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.l10n.bookingConfirmed)),
        );
      }
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(ErrorHandler.message(e))));
      }
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(bookingDetailProvider(bookingId));
    final df = DateFormat('dd MMM yyyy, HH:mm');

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: Text(context.l10n.bookingDetail)),
      body: async.when(
        loading: () => const Center(child: SgBrandLoader()),
        error: (e, _) => Center(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(ErrorHandler.message(e)),
              FilledButton(
                onPressed: () =>
                    ref.invalidate(bookingDetailProvider(bookingId)),
                child: Text(context.l10n.retry),
              ),
            ],
          ),
        ),
        data: (b) => ListView(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 32),
          children: [
            SgCard(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(
                          b.bookingNumber,
                          style: const TextStyle(
                            fontSize: 18,
                            fontWeight: FontWeight.w800,
                          ),
                        ),
                      ),
                      StatusBadge(b.status),
                    ],
                  ),
                  const SizedBox(height: 8),
                  Text(
                    b.customerName ?? context.l10n.customer(b.customerId),
                    style: const TextStyle(fontWeight: FontWeight.w600),
                  ),
                  Text(
                    df.format(b.pickupTime.toLocal()),
                    style: TextStyle(
                      fontSize: 12,
                      color: context.sg.textMuted,
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 12),
            SgSectionTitle(context.l10n.tripInfo),
            const SizedBox(height: 8),
            SgCard(
              child: Column(
                children: [
                  _Row(context.l10n.route,
                      b.routeName ?? context.l10n.route2(b.routeId)),
                  _Row(context.l10n.passengers, '${b.passengerCount}'),
                  _Row(context.l10n.amount,
                      'PKR ${b.totalAmount.toStringAsFixed(0)}'),
                  if (b.notes != null && b.notes!.isNotEmpty)
                    _Row(context.l10n.attendanceNotes, b.notes!),
                ],
              ),
            ),
            const SizedBox(height: 12),
            SgSectionTitle(context.l10n.dispatch),
            const SizedBox(height: 8),
            SgCard(
              child: Column(
                children: [
                  _Row(context.l10n.driver,
                      b.driverName ?? context.l10n.unassigned),
                  _Row(context.l10n.vehicleIdLabel,
                      b.vehicleName ?? context.l10n.unassigned),
                ],
              ),
            ),
            const SizedBox(height: 16),
            if (b.needsDispatch) ...[
              if (b.status.toLowerCase() == 'pending')
                FilledButton(
                  onPressed: () => _confirm(context, ref),
                  child: Text(context.l10n.confirmBooking),
                ),
              const SizedBox(height: 8),
              Row(
                children: [
                  Expanded(
                    child: OutlinedButton.icon(
                      onPressed: () => _assignDriver(context, ref),
                      icon: const Icon(Icons.person_add_alt_1_outlined),
                      label: Text(context.l10n.driver),
                    ),
                  ),
                  const SizedBox(width: 8),
                  Expanded(
                    child: OutlinedButton.icon(
                      onPressed: () => _assignVehicle(context, ref),
                      icon: const Icon(Icons.local_shipping_outlined),
                      label: Text(context.l10n.vehicleIdLabel),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 8),
              FilledButton.tonalIcon(
                onPressed: () => _createTrip(context, ref),
                icon: const Icon(Icons.route_outlined),
                label: Text(context.l10n.createOpsTrip),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _Row extends StatelessWidget {
  const _Row(this.label, this.value);
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 6),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 110,
            child: Text(
              label,
              style: TextStyle(fontSize: 13, color: context.sg.textMuted),
            ),
          ),
          Expanded(
            child: Text(
              value,
              style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w600),
            ),
          ),
        ],
      ),
    );
  }
}
