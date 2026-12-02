import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../../bookings/presentation/dispatch_pickers.dart';
import '../data/maintenance_api.dart';
import 'maintenance_notifier.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/l10n/ui_text.dart';

const _requestTypes = ['Corrective', 'Preventive', 'Breakdown'];
const _priorities = ['Low', 'Medium', 'High', 'Critical'];
const _categories = [
  'Engine',
  'Transmission',
  'Brake',
  'Tire',
  'Electrical',
  'Battery',
  'AC',
  'Body Damage',
  'Inspection',
  'Oil Change',
  'Breakdown',
  'Other',
];
const _maintenanceTypes = ['Preventive', 'Corrective', 'Emergency'];

Future<void> showCreateMaintenanceRequestSheet(
  BuildContext context,
  WidgetRef ref,
) async {
  final session = ref.read(fleetSessionProvider);
  if (session == null ||
      !session.hasPermission(FleetPermissions.maintenanceRequestCreate)) {
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(context.l10n.missingMaintenanceRequestCreate)),
    );
    return;
  }

  final created = await showModalBottomSheet<bool>(
    context: context,
    isScrollControlled: true,
    showDragHandle: true,
    backgroundColor: context.sg.card,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(AppRadii.xl)),
    ),
    builder: (_) => const _CreateRequestSheet(),
  );
  if (created == true && context.mounted) {
    await ref.read(maintenanceHubProvider.notifier).refresh();
    if (context.mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.l10n.serviceRequestCreated)),
      );
    }
  }
}

Future<void> showCreateWorkOrderSheet(
  BuildContext context,
  WidgetRef ref, {
  int? vehicleId,
  int? requestId,
  int? scheduleId,
}) async {
  final session = ref.read(fleetSessionProvider);
  if (session == null ||
      !session.hasPermission(FleetPermissions.maintenanceWorkOrderManage)) {
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(context.l10n.missingMaintenanceWorkorderManage)),
    );
    return;
  }

  final created = await showModalBottomSheet<bool>(
    context: context,
    isScrollControlled: true,
    showDragHandle: true,
    backgroundColor: context.sg.card,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(AppRadii.xl)),
    ),
    builder: (_) => _CreateWorkOrderSheet(
      initialVehicleId: vehicleId,
      requestId: requestId,
      scheduleId: scheduleId,
    ),
  );
  if (created == true && context.mounted) {
    await ref.read(maintenanceHubProvider.notifier).refresh();
    if (context.mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.l10n.workOrderCreated)),
      );
    }
  }
}

class _CreateRequestSheet extends ConsumerStatefulWidget {
  const _CreateRequestSheet();

  @override
  ConsumerState<_CreateRequestSheet> createState() =>
      _CreateRequestSheetState();
}

class _CreateRequestSheetState extends ConsumerState<_CreateRequestSheet> {
  final _desc = TextEditingController();
  final _location = TextEditingController();
  final _odometer = TextEditingController();
  int? _vehicleId;
  String _type = _requestTypes.first;
  String _priority = 'Medium';
  String _category = _categories.first;
  bool _busy = false;

  @override
  void dispose() {
    _desc.dispose();
    _location.dispose();
    _odometer.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_vehicleId == null) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.l10n.selectVehicle)),
      );
      return;
    }
    final desc = _desc.text.trim();
    if (desc.length < 10) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
            content: Text(context.l10n.descriptionNeedsAtLeast10Characters)),
      );
      return;
    }
    setState(() => _busy = true);
    try {
      await ref.read(maintenanceApiProvider).createRequest(
            vehicleId: _vehicleId!,
            requestType: _type,
            priority: _priority,
            issueCategory: _category,
            description: desc,
            breakdownLocation:
                _location.text.trim().isEmpty ? null : _location.text.trim(),
            odometerKm: double.tryParse(_odometer.text.trim().replaceAll(',', '')),
          );
      if (mounted) Navigator.pop(context, true);
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ErrorHandler.message(e))),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final inset = MediaQuery.viewInsetsOf(context).bottom;
    return Padding(
      padding: EdgeInsets.fromLTRB(16, 0, 16, 16 + inset),
      child: SingleChildScrollView(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              context.l10n.newServiceRequest,
              style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
            ),
            const SizedBox(height: 14),
            ListTile(
              contentPadding: EdgeInsets.zero,
              title: Text(
                _vehicleId == null
                    ? context.l10n.selectVehicle2
                    : context.l10n.vehicle(_vehicleId!),
              ),
              trailing: const Icon(Icons.directions_car_outlined),
              onTap: _busy
                  ? null
                  : () async {
                      final id = await pickVehicleId(
                        context,
                        ref,
                        pickerContext: AssignPickerContext.vehicle,
                        filterAssignableOnly: false,
                        warnOnOccupied: false,
                      );
                      if (id != null) setState(() => _vehicleId = id);
                    },
            ),
            const SizedBox(height: 8),
            DropdownButtonFormField<String>(
              initialValue: _type,
              decoration: InputDecoration(labelText: context.l10n.requestType),
              items: _requestTypes
                  .map((e) => DropdownMenuItem(
                        value: e,
                        child: Text(trUi(context.l10n, e)),
                      ))
                  .toList(),
              onChanged: _busy ? null : (v) => setState(() => _type = v!),
            ),
            const SizedBox(height: 8),
            DropdownButtonFormField<String>(
              initialValue: _priority,
              decoration: InputDecoration(labelText: context.l10n.priority),
              items: _priorities
                  .map((e) => DropdownMenuItem(
                        value: e,
                        child: Text(trUi(context.l10n, e)),
                      ))
                  .toList(),
              onChanged: _busy ? null : (v) => setState(() => _priority = v!),
            ),
            const SizedBox(height: 8),
            DropdownButtonFormField<String>(
              initialValue: _category,
              decoration: InputDecoration(labelText: context.l10n.category),
              items: _categories
                  .map((e) => DropdownMenuItem(
                        value: e,
                        child: Text(trUi(context.l10n, e)),
                      ))
                  .toList(),
              onChanged: _busy ? null : (v) => setState(() => _category = v!),
            ),
            const SizedBox(height: 8),
            SgSheetTextFormField(
              controller: _desc,
              label: context.l10n.description,
              hint: context.l10n.describeIssueMin10Chars,
              maxLines: 4,
            ),
            const SizedBox(height: 8),
            SgSheetTextFormField(
              controller: _location,
              label: context.l10n.breakdownLocationOptional,
            ),
            const SizedBox(height: 8),
            SgSheetTextFormField(
              controller: _odometer,
              label: 'Odometer km (optional)',
              keyboardType: TextInputType.number,
            ),
            const SizedBox(height: 16),
            FilledButton(
              onPressed: _busy ? null : _submit,
              child: _busy
                  ? const SizedBox(
                      height: 20,
                      width: 20,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : Text(context.l10n.createRequest),
            ),
          ],
        ),
      ),
    );
  }
}

class _CreateWorkOrderSheet extends ConsumerStatefulWidget {
  const _CreateWorkOrderSheet({
    this.initialVehicleId,
    this.requestId,
    this.scheduleId,
  });

  final int? initialVehicleId;
  final int? requestId;
  final int? scheduleId;

  @override
  ConsumerState<_CreateWorkOrderSheet> createState() =>
      _CreateWorkOrderSheetState();
}

class _CreateWorkOrderSheetState extends ConsumerState<_CreateWorkOrderSheet> {
  final _service = TextEditingController();
  final _notes = TextEditingController();
  late int? _vehicleId;
  String _type = _maintenanceTypes.first;
  String _priority = 'Medium';
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _vehicleId = widget.initialVehicleId;
  }

  @override
  void dispose() {
    _service.dispose();
    _notes.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_vehicleId == null) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.l10n.selectVehicle)),
      );
      return;
    }
    setState(() => _busy = true);
    try {
      await ref.read(maintenanceApiProvider).createWorkOrder(
            vehicleId: _vehicleId!,
            requestId: widget.requestId,
            scheduleId: widget.scheduleId,
            serviceTypeName:
                _service.text.trim().isEmpty ? null : _service.text.trim(),
            maintenanceType: _type,
            priority: _priority,
            notes: _notes.text.trim().isEmpty ? null : _notes.text.trim(),
          );
      if (mounted) Navigator.pop(context, true);
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ErrorHandler.message(e))),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final inset = MediaQuery.viewInsetsOf(context).bottom;
    return Padding(
      padding: EdgeInsets.fromLTRB(16, 0, 16, 16 + inset),
      child: SingleChildScrollView(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              context.l10n.newWorkOrder,
              style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
            ),
            const SizedBox(height: 14),
            ListTile(
              contentPadding: EdgeInsets.zero,
              title: Text(
                _vehicleId == null
                    ? context.l10n.selectVehicle2
                    : context.l10n.vehicle(_vehicleId!),
              ),
              trailing: const Icon(Icons.directions_car_outlined),
              onTap: _busy || widget.initialVehicleId != null
                  ? null
                  : () async {
                      final id = await pickVehicleId(
                        context,
                        ref,
                        pickerContext: AssignPickerContext.vehicle,
                        filterAssignableOnly: false,
                        warnOnOccupied: false,
                      );
                      if (id != null) setState(() => _vehicleId = id);
                    },
            ),
            DropdownButtonFormField<String>(
              initialValue: _type,
              decoration: InputDecoration(labelText: context.l10n.maintenanceType),
              items: _maintenanceTypes
                  .map((e) => DropdownMenuItem(
                        value: e,
                        child: Text(trUi(context.l10n, e)),
                      ))
                  .toList(),
              onChanged: _busy ? null : (v) => setState(() => _type = v!),
            ),
            const SizedBox(height: 8),
            DropdownButtonFormField<String>(
              initialValue: _priority,
              decoration: InputDecoration(labelText: context.l10n.priority),
              items: _priorities
                  .map((e) => DropdownMenuItem(
                        value: e,
                        child: Text(trUi(context.l10n, e)),
                      ))
                  .toList(),
              onChanged: _busy ? null : (v) => setState(() => _priority = v!),
            ),
            const SizedBox(height: 8),
            SgSheetTextFormField(
              controller: _service,
              label: context.l10n.serviceType,
              hint: context.l10n.eGOilChange,
            ),
            const SizedBox(height: 8),
            SgSheetTextFormField(
              controller: _notes,
              label: context.l10n.notesOptional,
              maxLines: 3,
            ),
            const SizedBox(height: 16),
            FilledButton(
              onPressed: _busy ? null : _submit,
              child: _busy
                  ? const SizedBox(
                      height: 20,
                      width: 20,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : Text(context.l10n.createWorkOrder),
            ),
          ],
        ),
      ),
    );
  }
}
