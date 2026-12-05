import 'package:intl/intl.dart';

import 'fuel_model.dart';

/// A fill-up this far above the last reading is probably a typo.
const kOdometerJumpWarnKm = 1500;

double? _parse(String? v) =>
    v == null ? null : double.tryParse(v.trim().replaceAll(',', '.'));

/// The server rejects a price of 0 (PricePerLiter > 0), so the form does too.
String? validatePricePerLiter(String? v) {
  if (v == null || v.trim().isEmpty) return 'Required';
  final n = _parse(v);
  if (n == null || n <= 0) return 'Enter a price above 0';
  return null;
}

/// The server rejects an odometer of 0 (OdometerReading > 0).
String? validateOdometer(String? v) {
  if (v == null || v.trim().isEmpty) return 'Required';
  final n = int.tryParse(v.trim());
  if (n == null) return 'Invalid';
  if (n <= 0) return 'Enter a reading above 0';
  return null;
}

/// Highest odometer logged for [vehicleId] in the driver's fuel history.
double? lastOdometerFor(int? vehicleId, List<FuelLog> history) {
  if (vehicleId == null) return null;
  double? last;
  for (final log in history) {
    final odo = log.odometerReading;
    if (log.vehicleId != vehicleId || odo == null || odo <= 0) continue;
    if (last == null || odo > last) last = odo;
  }
  return last;
}

/// A message for a reading that looks wrong next to the last fill-up, or
/// null. The driver can still save (odometers do get replaced).
String? odometerWarning({required double reading, required double? last}) {
  if (last == null) return null;
  final fmt = NumberFormat('#,##0');
  if (reading < last) {
    return 'This reading (${fmt.format(reading)} km) is lower than the last '
        'fill-up for this vehicle (${fmt.format(last)} km).';
  }
  final jump = reading - last;
  if (jump > kOdometerJumpWarnKm) {
    return 'This reading is ${fmt.format(jump)} km more than the last '
        'fill-up for this vehicle (${fmt.format(last)} km).';
  }
  return null;
}
