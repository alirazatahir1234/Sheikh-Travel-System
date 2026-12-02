/// Fixed safety advice for an inspection defect, from the checklist item's words (design screen 6). Rules, not AI;
/// null when there is nothing specific to say.
String? inspectionDefectAdvice(String itemLabel, String status) {
  if (status != 'Fail' && status != 'Warning') return null;
  final t = itemLabel.toLowerCase();
  final fail = status == 'Fail';
  if (t.contains('brake')) {
    return fail ? 'Do not drive until the workshop checks the brakes.' : 'Drive gently; the workshop is told.';
  }
  if (t.contains('tyre') || t.contains('tire') || t.contains('tread') || t.contains('wheel')) {
    return fail ? 'Do not drive on this tyre; the workshop is told.' : 'Keep below 80 km/h today; the workshop is told.';
  }
  if (t.contains('steer')) return 'Do not drive until the steering is checked.';
  if (t.contains('leak') || t.contains('fluid') || t.contains('oil') || t.contains('coolant')) {
    return 'Check the fluid level before driving; stop if a warning light comes on.';
  }
  if (t.contains('warning light') || t.contains('dashboard')) {
    return 'A red warning light means stop; amber means drive to the workshop today.';
  }
  if (t.contains('light') || t.contains('indicator')) return 'Avoid driving after dark until it is fixed.';
  if (t.contains('belt') || t.contains('extinguisher')) return 'Safety equipment must be fixed before passengers ride.';
  if (t.contains('mirror') || t.contains('wiper')) return 'Drive with extra care; the workshop is told.';
  return fail ? 'The workshop is told. Ask your manager before driving if it feels unsafe.' : null;
}

/// Number of items marked as a defect or to watch.
int inspectionDefectCount(Iterable<String> statuses) => statuses.where((s) => s == 'Fail' || s == 'Warning').length;
