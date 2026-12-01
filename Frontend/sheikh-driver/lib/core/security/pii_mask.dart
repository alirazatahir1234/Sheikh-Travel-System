/// Masks all but the last [visible] characters of a sensitive identifier
/// (tracker IMEI, driver CNIC) for roles that may not see it in full.
/// Returns '—' for an empty value and never reveals the length.
String maskTail(String? value, {int visible = 4}) {
  final v = (value ?? '').trim();
  if (v.isEmpty) return '—';
  if (v.length <= visible) return '••••';
  return '•••• ${v.substring(v.length - visible)}';
}
