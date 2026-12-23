/**
 * Tracker models the backend's catalog knows (moved from the old vehicle wizard). Registering a tracker sends
 * the key; a label the catalog does not know would register as the first model, so the form only offers these.
 */
export const TRACKER_CATALOG: readonly { key: string; label: string; vendor: string }[] = [
  { key: 'teltonika_fmb920', label: 'Teltonika FMB920', vendor: 'Teltonika' },
  { key: 'teltonika_fmb140', label: 'Teltonika FMB140', vendor: 'Teltonika' },
  { key: 'teltonika_fmb001', label: 'Teltonika FMB001', vendor: 'Teltonika' },
  { key: 'teltonika_fmc001', label: 'Teltonika FMC001', vendor: 'Teltonika' },
  { key: 'jimi_vg03', label: 'Jimi VG03', vendor: 'Jimi IoT' },
  { key: 'jimi_ev26r', label: 'Jimi EV26R', vendor: 'Jimi IoT' },
  { key: 'jimi_gt06', label: 'Jimi GT06', vendor: 'Jimi IoT' },
  { key: 'concox_gt06n', label: 'Concox GT06N', vendor: 'Concox' },
  { key: 'queclink_gv75', label: 'Queclink GV75', vendor: 'Queclink' },
];

/** The catalog entry for a key or label; the first model when it is empty or unknown (as the old wizard did). */
export function trackerModel(keyOrLabel: string | null | undefined): { key: string; label: string; vendor: string } {
  const raw = keyOrLabel?.trim() ?? '';
  return TRACKER_CATALOG.find((m) => m.key === raw)
    ?? TRACKER_CATALOG.find((m) => m.label.toLowerCase() === raw.toLowerCase())
    ?? TRACKER_CATALOG[0];
}
