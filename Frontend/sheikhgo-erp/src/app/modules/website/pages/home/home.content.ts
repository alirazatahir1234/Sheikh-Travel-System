/**
 * Homepage v2 copy. Every string is a `home.v2.*` i18n key with its English text as the
 * fallback, so Arabic/German show English until the keys are added to messages.*.ts.
 */
export type Copy = { readonly k: string; readonly en: string };
export const c = (k: string, en: string): Copy => ({ k: `home.v2.${k}`, en });

export type ChipTone = 'ok' | 'warn' | 'bad' | 'muted' | 'info';

export interface HomeShowcaseTab {
  id: string;
  link: string;
  label: Copy;
  title: Copy;
  desc: Copy;
  window: Copy;
  bullets: Copy[];
  /** Illustrative sample rows for the mock screen — not customer data. */
  rows: { a: string; b: string; status: string; tone: ChipTone }[];
}

export const HOME_TABS: readonly HomeShowcaseTab[] = [
  {
    id: 'tracking', link: '/live-tracking',
    label: c('tab.tracking.label', 'Live tracking'),
    title: c('tab.tracking.title', 'Live tracking & route playback'),
    desc: c('tab.tracking.desc', 'See where every vehicle is right now, then replay any day or week with speed, stops and events on one timeline.'),
    window: c('tab.tracking.window', 'Live map'),
    bullets: [
      c('tab.tracking.b1', 'Live status, speed and ignition for every vehicle'),
      c('tab.tracking.b2', 'Day and week playback with a speed timeline'),
      c('tab.tracking.b3', 'Geofence entry and exit alerts'),
      c('tab.tracking.b4', 'Export trips to PDF, Excel, CSV, GPX, KML or GeoJSON'),
    ],
    rows: [
      { a: 'LEA-4521', b: 'GT Road, Gujranwala', status: 'Moving · 62 km/h', tone: 'ok' },
      { a: 'LHR-0917', b: 'Depot geofence', status: 'Idle · 14 min', tone: 'warn' },
      { a: 'SKT-3380', b: 'Pasrur', status: 'Parked · 1 h 12 m', tone: 'muted' },
      { a: 'MUX-2210', b: 'Multan Road, Lahore', status: 'Moving · 48 km/h', tone: 'ok' },
    ],
  },
  {
    id: 'safety', link: '/driver-performance',
    label: c('tab.safety.label', 'Driver safety'),
    title: c('tab.safety.title', 'Safer drivers, fewer incidents'),
    desc: c('tab.safety.desc', 'Spot risky driving early and coach drivers with facts, not guesses.'),
    window: c('tab.safety.window', 'Driver performance'),
    bullets: [
      c('tab.safety.b1', 'Fatigue detection the driver must acknowledge'),
      c('tab.safety.b2', 'Digital driver verification'),
      c('tab.safety.b3', 'Driver performance scores and ratings'),
      c('tab.safety.b4', 'Accident-risk insights'),
    ],
    rows: [
      { a: 'Driver A', b: 'No alerts this week', status: 'Score 92', tone: 'ok' },
      { a: 'Driver B', b: '3 overspeed alerts', status: 'Coach', tone: 'warn' },
      { a: 'Driver C', b: 'Fatigue alert acknowledged', status: 'Review', tone: 'bad' },
    ],
  },
  {
    id: 'fuel', link: '/fuel-management',
    label: c('tab.fuel.label', 'Fuel'),
    title: c('tab.fuel.title', 'Fuel monitoring that catches waste'),
    desc: c('tab.fuel.desc', 'Fuel-level sensors show every refill and every sudden drop, so theft and waste stop hiding in receipts.'),
    window: c('tab.fuel.window', 'Fuel events'),
    bullets: [
      c('tab.fuel.b1', 'Fuel-sensor readings in the app'),
      c('tab.fuel.b2', 'Refills and sudden drops flagged'),
      c('tab.fuel.b3', 'Mileage dashboard per vehicle'),
      c('tab.fuel.b4', 'Fuel records per vehicle'),
    ],
    rows: [
      { a: 'LEA-4521', b: 'Refill +45 L · 09:12', status: 'Normal', tone: 'ok' },
      { a: 'LHR-0917', b: 'Sudden drop −18 L · 02:40', status: 'Check', tone: 'bad' },
      { a: 'SKT-3380', b: 'This week', status: '11.2 km/L', tone: 'muted' },
    ],
  },
  {
    id: 'maintenance', link: '/predictive-maintenance',
    label: c('tab.maint.label', 'Maintenance'),
    title: c('tab.maint.title', 'Maintenance before breakdowns'),
    desc: c('tab.maint.desc', 'Plan service by distance or date and keep a full history for every vehicle.'),
    window: c('tab.maint.window', 'Service schedule'),
    bullets: [
      c('tab.maint.b1', 'Service schedules by km or date'),
      c('tab.maint.b2', 'Reminders before service is due'),
      c('tab.maint.b3', 'Maintenance history per vehicle'),
      c('tab.maint.b4', 'Document expiry tracking'),
    ],
    rows: [
      { a: 'LEA-4521', b: 'Oil change', status: 'Due in 320 km', tone: 'warn' },
      { a: 'MUX-2210', b: 'Tyre rotation', status: 'Done', tone: 'ok' },
      { a: 'LHR-0917', b: 'Fitness certificate', status: 'Due 12 Dec', tone: 'muted' },
    ],
  },
  {
    id: 'trips', link: '/transportation-operations',
    label: c('tab.trips.label', 'Trips & billing'),
    title: c('tab.trips.title', 'From booking to invoice'),
    desc: c('tab.trips.desc', 'Take bookings, assign the right driver and send the invoice when the trip ends.'),
    window: c('tab.trips.window', 'Trips'),
    bullets: [
      c('tab.trips.b1', 'Bookings and smart trip assignment'),
      c('tab.trips.b2', 'Drivers start and finish trips in the app'),
      c('tab.trips.b3', 'Trip invoices emailed to clients'),
      c('tab.trips.b4', 'Driver wallets and cash-out approvals'),
    ],
    rows: [
      { a: 'TRP-1042', b: 'Lahore → Gujranwala', status: 'In progress', tone: 'ok' },
      { a: 'TRP-1041', b: 'Sialkot → Lahore', status: 'Invoiced', tone: 'info' },
      { a: 'TRP-1039', b: 'Multan → Lahore', status: 'Paid', tone: 'muted' },
    ],
  },
  {
    id: 'ai', link: '/ai-solutions',
    label: c('tab.ai.label', 'Fleet AI'),
    title: c('tab.ai.title', 'Answers from your own data'),
    desc: c('tab.ai.desc', 'Ask a question in plain language and get an answer from your trips, stops and alerts.'),
    window: c('tab.ai.window', 'Fleet AI'),
    bullets: [
      c('tab.ai.b1', 'Questions in plain language'),
      c('tab.ai.b2', 'Answers from your own fleet data'),
      c('tab.ai.b3', 'Spot idling, overspeed and fuel issues faster'),
      c('tab.ai.b4', 'Multilingual voice commands in the driver app'),
    ],
    rows: [
      { a: 'You asked', b: 'Which trucks idled over 30 min today?', status: 'Question', tone: 'info' },
      { a: 'LHR-0917', b: 'Idled at Depot', status: '44 min', tone: 'warn' },
      { a: 'SKT-3380', b: 'Idled in Pasrur', status: '36 min', tone: 'warn' },
    ],
  },
];

export const HOME_FEATURES = [
  { icon: 'my_location', link: '/live-tracking', t: c('feat.map.t', 'Live map'), d: c('feat.map.d', 'Status, speed and ignition for every vehicle.') },
  { icon: 'history', link: '/gps-tracking', t: c('feat.playback.t', 'Route playback'), d: c('feat.playback.d', 'Replay any trip, day or week.') },
  { icon: 'fence', link: '/gps-tracking', t: c('feat.geo.t', 'Geofences'), d: c('feat.geo.d', 'Depots, sites and no-go zones with alerts.') },
  { icon: 'notifications_active', link: '/gps-alerts', t: c('feat.alerts.t', 'Instant alerts'), d: c('feat.alerts.d', 'Overspeed, idling, ignition, panic and device events.') },
  { icon: 'bar_chart', link: '/features', t: c('feat.reports.t', 'Reports & exports'), d: c('feat.reports.d', 'Trips, stops and mileage in six formats.') },
  { icon: 'build', link: '/predictive-maintenance', t: c('feat.maint.t', 'Maintenance reminders'), d: c('feat.maint.d', 'Service due by km or date.') },
  { icon: 'verified_user', link: '/driver-performance', t: c('feat.drivers.t', 'Driver scores'), d: c('feat.drivers.d', 'Performance, ratings and accident risk.') },
  { icon: 'link', link: '/client-tracking', t: c('feat.client.t', 'Client tracking links'), d: c('feat.client.d', 'Share a live trip link with your customer.') },
  { icon: 'smartphone', link: '/features', t: c('feat.apps.t', 'Mobile apps'), d: c('feat.apps.d', 'Android and iOS for managers and drivers.') },
] as const;

export const HOME_INDUSTRIES = [
  { icon: 'local_shipping', link: '/logistics-fleet', t: c('ind.logistics.t', 'Transport & logistics'), d: c('ind.logistics.d', 'Trucks, trailers and goods carriers.') },
  { icon: 'car_rental', link: '/vehicle-rental', t: c('ind.rental.t', 'Car & vehicle rental'), d: c('ind.rental.d', 'Know where every rental car is.') },
  { icon: 'directions_bus', link: '/transportation-operations', t: c('ind.travel.t', 'Travel & tours'), d: c('ind.travel.d', 'Buses, vans and coaches on schedule.') },
  { icon: 'inventory_2', link: '/logistics-fleet', t: c('ind.distribution.t', 'Distribution & FMCG'), d: c('ind.distribution.d', 'Feed, food and goods delivery.') },
  { icon: 'groups', link: '/transportation-operations', t: c('ind.staff.t', 'Staff & school transport'), d: c('ind.staff.d', 'Safe pick-ups, on time.') },
  { icon: 'construction', link: '/fleet-management', t: c('ind.construction.t', 'Construction & equipment'), d: c('ind.construction.d', 'Machines and site vehicles.') },
  { icon: 'handyman', link: '/fleet-management', t: c('ind.service.t', 'Field service'), d: c('ind.service.d', 'Technicians and service vans.') },
  { icon: 'apartment', link: '/fleet-management', t: c('ind.corporate.t', 'Corporate & government'), d: c('ind.corporate.d', 'Pool cars and official fleets.') },
] as const;
