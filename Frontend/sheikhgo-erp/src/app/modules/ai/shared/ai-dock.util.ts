/**
 * Pure helpers for the docked SheikhGo AI assistant (design canvas screens 1–4).
 * Kept free of Angular so they are trivially unit-testable.
 */

const PAGE_LABELS: Readonly<Record<string, string>> = {
  dashboard: 'Dashboard',
  vehicles: 'Vehicles',
  'fleet-v2': 'Fleet',
  fleet: 'Fleet',
  drivers: 'Drivers',
  trips: 'Trips',
  'my-trips': 'My trips',
  bookings: 'Bookings',
  customers: 'Customers',
  invoices: 'Invoices',
  payments: 'Payments',
  settlements: 'Settlements',
  'fuel-logs': 'Fuel',
  'fuel-management': 'Fuel',
  maintenance: 'Service & maintenance',
  'predictive-maintenance': 'Predictive maintenance',
  'gps-tracking': 'GPS tracking',
  'live-tracking': 'Live map',
  tracking: 'Live map',
  'gps-alerts': 'GPS alerts',
  'driver-performance': 'Driver performance',
  'driver-wallets': 'Driver wallets',
  'driver-allowance-rules': 'Driver allowances',
  'driver-ratings': 'Driver ratings',
  'accident-risk': 'Accident risk',
  rental: 'Rental',
  routes: 'Routes',
  reports: 'Reports',
  travel: 'Travel',
  whatsapp: 'WhatsApp',
  users: 'Users',
  settings: 'Settings',
  'audit-logs': 'Audit logs',
  notifications: 'Notifications',
  'cargo-clearance': 'Cargo Clearance',
  platform: 'Platform',
  ai: 'SheikhGo AI'
};

const SUB_LABELS: Readonly<Record<string, string>> = {
  map: 'Live map',
  live: 'Live map',
  'live-map': 'Live map',
  history: 'History',
  geofences: 'Geofences',
  assignments: 'Assignments',
  'work-orders': 'Work orders',
  reports: 'Reports',
  dashboard: 'Dashboard',
  commands: 'Command center',
  briefing: 'Briefing',
  settings: 'Settings',
  importers: 'Importers',
  shipments: 'Shipments',
  'follow-ups': 'Follow-ups',
  partners: 'Partners & Demurrage',
  warehouse: 'Warehouse & Tracking'
};

function titleCase(seg: string): string {
  return seg
    .split('-')
    .filter(Boolean)
    .map(w => w.charAt(0).toUpperCase() + w.slice(1))
    .join(' ');
}

/** "Looking at" label for the current ERP route, e.g. `/fleet-v2/assignments` → "Fleet · Assignments". */
export function pageContextFromUrl(url: string | null | undefined): string {
  const path = (url ?? '').split(/[?#]/)[0];
  const segs = path.split('/').filter(s => !!s && !/^\d+$/.test(s) && !/^[0-9a-f-]{16,}$/i.test(s));
  if (!segs.length) return 'Dashboard';
  const head = PAGE_LABELS[segs[0]] ?? titleCase(segs[0]);
  const sub = segs.slice(1).map(s => SUB_LABELS[s]).find(Boolean);
  return sub && sub !== head ? `${head} · ${sub}` : head;
}

/** Vehicle selected on the page, from its `?vehicleId=` query (GPS History, Live map, Alerts…), else null. */
export function pageVehicleIdFromUrl(url: string | null | undefined): number | null {
  const query = (url ?? '').split('#')[0].split('?')[1];
  if (!query) return null;
  const raw = new URLSearchParams(query).get('vehicleId');
  if (!raw || !/^\d+$/.test(raw)) return null;
  const id = Number(raw);
  return Number.isSafeInteger(id) && id > 0 ? id : null;
}

const ACTION_PATTERNS: readonly RegExp[] = [
  // English imperatives that change data
  /^\s*(please\s+)?(assign|reassign|unassign|close|cancel|create|open|book|schedule|send|message|whatsapp|notify|mark|approve|reject|extend|start|stop|add|update|delete|remove)\b/i,
  /\b(assign|reassign)\b.+\b(to|from)\b/i,
  // Roman Urdu commands ("de do", "kar do", "bana do", "bhej do", "band kar do")
  /\b(de\s*do|dedo|kar\s*do|kardo|bana\s*do|banado|bhej\s*do|bhejdo|laga\s*do|hata\s*do|band\s*kar)\b/i
];

/**
 * True when the message asks the assistant to change something, so it must go through the
 * chat endpoint that plans writes and waits for approval. Questions stay on the read path.
 */
export function looksLikeActionRequest(text: string | null | undefined): boolean {
  const t = (text ?? '').trim();
  if (!t) return false;
  if (/\?\s*$/.test(t) && !/\b(can you|could you|will you)\b/i.test(t)) return false;
  return ACTION_PATTERNS.some(p => p.test(t));
}

/** `GetFleetHealth` / `get_live_positions` / `fleet.getVehicles` → "fleet health" / "live positions" / "vehicles". */
export function humanizeTool(name: string | null | undefined): string {
  let n = (name ?? '').trim().replace(/^(mcp|tool):/i, '');
  if (!n) return '';
  n = n.includes('.') ? n.split('.').pop()! : n;
  n = n.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/[_-]+/g, ' ').toLowerCase().trim();
  n = n.replace(/^(get|list|run|fetch|query|search)\s+/, '');
  return n;
}

const MARKERS = new Set([
  'pending_confirm', 'confirm_executed', 'confirm_failed', 'conversation_clarify', 'llm', 'rules',
  'llm_chat', 'mcp_bridge', 'mcp_tool_loop', 'mcp_tool_loop_safe', 'mcp_turn_timeout'
]);

/** Answer modes that mean the assistant could not get the data (e.g. "mcp+llm_error"). */
export function isFailedMode(mode: string | null | undefined): boolean {
  const m = (mode ?? '').toLowerCase();
  return m.endsWith('_error') || m === 'confirm_failed';
}

/** True when an answer is a fallback failure message even if the backend mode was not suffixed with `_error`. */
export function isFallbackFailureAnswer(text: string | null | undefined): boolean {
  const t = (text ?? '').trim().toLowerCase();
  if (!t) return true;
  return t.includes("couldn't retrieve that data")
    || t.includes('could not retrieve that data')
    || t.includes('couldn’t retrieve that data')
    || t.includes('could not retrieve the data');
}

/** True when the current ERP page context belongs to Cargo & Customs. */
export function isCargoContext(pageContext: string | null | undefined): boolean {
  const p = (pageContext ?? '').toLowerCase();
  return p.includes('cargo');
}

export interface QuickChip {
  label: string;
  /** Question sent (or put in the input when `send` is false). */
  text: string;
  /** False = fill the input and let the user finish the question (e.g. add a plate). */
  send: boolean;
}

/**
 * Chips above the input. On Cargo Clearance pages, shows Cargo-specific chips;
 * otherwise shows Fleet/GPS chips scoped to the selected vehicle if any.
 */
export function quickChips(pageVehicleId: number | null | undefined, pageContext?: string | null): QuickChip[] {
  if (isCargoContext(pageContext)) {
    return [
      { label: 'Active Importers', text: 'How many active importers are in Cargo & Customs?', send: true },
      { label: 'Pending Shipments', text: 'Show pending cargo shipments and clearance status', send: true },
      { label: 'Demurrage Alerts', text: 'Are there any active demurrage or port delay alerts?', send: true },
      { label: 'Overdue Follow-ups', text: 'Show open or overdue cargo follow-up tasks', send: true }
    ];
  }
  const hasVehicle = typeof pageVehicleId === 'number' && pageVehicleId > 0;
  return hasVehicle
    ? [
        { label: 'Where is it?', text: 'Where is this vehicle right now?', send: true },
        { label: "Today's playback", text: 'Where did this vehicle stop today, and for how long?', send: true },
        { label: 'Alerts', text: 'Show the alerts for this vehicle today', send: true },
        { label: 'Offline vehicles', text: 'Which vehicles are offline right now?', send: true }
      ]
    : [
        { label: 'Where is…', text: 'Where is ', send: false },
        { label: "Today's playback", text: 'Where did this vehicle stop today: ', send: false },
        { label: 'Alerts', text: 'Show today’s GPS alerts for the fleet', send: true },
        { label: 'Offline vehicles', text: 'Which vehicles are offline right now?', send: true }
      ];
}

/** "Checked live positions and assignments · 1.2 s" — null when nothing was checked. */
export function traceLabel(tools: readonly (string | null | undefined)[], elapsedMs?: number | null): string | null {
  const names = Array.from(
    new Set(
      tools
        .filter((t): t is string => !!t && !MARKERS.has(t.toLowerCase()))
        .map(humanizeTool)
        .filter(Boolean)
    )
  ).slice(0, 4);
  const time = typeof elapsedMs === 'number' && elapsedMs >= 0 ? `${(elapsedMs / 1000).toFixed(1)} s` : '';
  if (!names.length) return time ? `Answered · ${time}` : null;
  const list = names.length === 1 ? names[0] : `${names.slice(0, -1).join(', ')} and ${names[names.length - 1]}`;
  return `Checked ${list}${time ? ' · ' + time : ''}`;
}

export interface BriefingItem {
  title: string;
  tone: 'red' | 'amber' | 'purple' | 'neutral';
  question: string;
}

/** Split a digest body ("• 3 vehicles offline\n• …") into briefing items with a follow-up question each. */
export function parseBriefingBody(body: string | null | undefined): BriefingItem[] {
  return (body ?? '')
    .split(/\r?\n/)
    .map(l => l.replace(/^\s*[•\-*]\s*/, '').trim())
    .filter(Boolean)
    .map(title => {
      const lower = title.toLowerCase();
      const zero = /^0\b/.test(title);
      const tone: BriefingItem['tone'] = zero
        ? 'neutral'
        : /critical|offline|overspeed/.test(lower)
          ? 'red'
          : /maintenance|due|expir/.test(lower)
            ? 'amber'
            : 'purple';
      return { title, tone, question: `Show me the details: ${title}` };
    });
}

/** Ordered by urgency; zero-count items last. */
export function sortBriefing(items: BriefingItem[]): BriefingItem[] {
  const rank: Record<BriefingItem['tone'], number> = { red: 0, amber: 1, purple: 2, neutral: 3 };
  return [...items].sort((a, b) => rank[a.tone] - rank[b.tone]);
}
