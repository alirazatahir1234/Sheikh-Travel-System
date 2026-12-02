/**
 * Features page v2 copy. Strings are `features.v2.*` i18n keys with English fallbacks,
 * so Arabic/German show English until the keys are added to messages.*.ts.
 */
export type Copy = { readonly k: string; readonly en: string };
const c = (k: string, en: string): Copy => ({ k: `features.v2.${k}`, en });

export const FEATURE_JUMPS = [
  { id: 'modules', label: c('jump.all', 'All modules') },
  { id: 'tracking', label: c('jump.tracking', 'Tracking') },
  { id: 'maintenance', label: c('jump.maint', 'Maintenance & Fuel') },
  { id: 'ai', label: c('jump.ai', 'Reports & AI') },
  { id: 'apps', label: c('jump.apps', 'Apps') },
  { id: 'integrations', label: c('jump.hw', 'Hardware & APIs') },
  { id: 'enterprise', label: c('jump.ent', 'Enterprise') },
  { id: 'faq', label: c('jump.faq', 'FAQ') },
] as const;

export const FEATURE_SUITES = [
  {
    icon: 'location_on', title: c('suite.tracking.t', 'Visibility & Tracking'),
    cta: c('suite.tracking.cta', 'See tracking'), link: '/live-tracking',
    items: [
      c('suite.tracking.i1', 'Real-time GPS map & vehicle status'),
      c('suite.tracking.i2', 'Trip history & route playback'),
      c('suite.tracking.i3', 'Geofences, zones & POIs'),
      c('suite.tracking.i4', 'Live sharing links for customers'),
      c('suite.tracking.i5', 'Ignition, idle & stop detection'),
    ],
  },
  {
    icon: 'event_note', title: c('suite.ops.t', 'Operations'),
    cta: c('suite.ops.cta', 'See operations'), link: '/transportation-operations',
    items: [
      c('suite.ops.i1', 'Trip creation, dispatch & assignment'),
      c('suite.ops.i2', 'Bookings & customer requests'),
      c('suite.ops.i3', 'Vehicle rental & contracts'),
      c('suite.ops.i4', 'Vehicle & asset register'),
      c('suite.ops.i5', 'Customer portal'),
    ],
  },
  {
    icon: 'verified_user', title: c('suite.drivers.t', 'Drivers & Safety'),
    cta: c('suite.drivers.cta', 'See driver tools'), link: '/driver-performance',
    items: [
      c('suite.drivers.i1', 'Driver profiles, licences & documents'),
      c('suite.drivers.i2', 'Attendance & duty hours'),
      c('suite.drivers.i3', 'Overspeed & harsh-driving events'),
      c('suite.drivers.i4', 'Driver performance scorecards'),
      c('suite.drivers.i5', 'Accident-risk scores'),
    ],
  },
  {
    icon: 'build', title: c('suite.maint.t', 'Maintenance & Fuel'),
    cta: c('suite.maint.cta', 'See maintenance'), link: '/predictive-maintenance',
    items: [
      c('suite.maint.i1', 'Preventive service schedules'),
      c('suite.maint.i2', 'Work orders & service history'),
      c('suite.maint.i3', 'Fuel logs and cost per km'),
      c('suite.maint.i4', 'Fuel-level sensor & theft alerts'),
      c('suite.maint.i5', 'Document & licence expiry reminders'),
    ],
  },
  {
    icon: 'receipt_long', title: c('suite.finance.t', 'Finance & Billing'),
    cta: c('suite.finance.cta', 'See pricing'), link: '/pricing',
    items: [
      c('suite.finance.i1', 'Invoices from trips & rentals'),
      c('suite.finance.i2', 'Payments & receivables'),
      c('suite.finance.i3', 'Driver wallets & cash-out approvals'),
      c('suite.finance.i4', 'Expenses per vehicle & driver'),
      c('suite.finance.i5', 'Multi-currency: USD, AED, PKR'),
    ],
  },
  {
    icon: 'insights', title: c('suite.ai.t', 'Analytics & AI'),
    cta: c('suite.ai.cta', 'See SheikhGo AI'), link: '/ai-solutions',
    items: [
      c('suite.ai.i1', 'Role-based dashboards'),
      c('suite.ai.i2', 'Utilisation, distance & idle reports'),
      c('suite.ai.i3', 'Anomaly detection for admin review'),
      c('suite.ai.i4', 'Export to Excel, PDF, CSV & KML'),
      c('suite.ai.i5', 'SheikhGo AI fleet assistant'),
    ],
  },
] as const;

export const FEATURE_APPS = [
  { tag: c('apps.web.tag', 'Web · Admin portal'), t: c('apps.web.t', 'Fleet managers'), d: c('apps.web.d', 'Tracking, dispatch, maintenance, billing and reports, with role-based access for each team.') },
  { tag: c('apps.driver.tag', 'Android & iOS · Driver app'), t: c('apps.driver.t', 'Drivers'), d: c('apps.driver.d', 'Assigned trips, attendance check-in, fuel and expense entry with photos. Works offline and syncs later.') },
  { tag: c('apps.customer.tag', 'Web · Customer portal'), t: c('apps.customer.t', 'Your customers'), d: c('apps.customer.d', 'Book trips or rentals, follow vehicles live and download invoices without calling your office.') },
] as const;

/**
 * `t` is keyed like everything else so the one non-brand entry ("Fuel sensors")
 * can be translated; the brand and protocol names keep their Latin spelling in
 * Arabic, so their keys simply resolve back to the same string.
 */
export const FEATURE_HARDWARE = [
  { t: c('hw.name.teltonika', 'Teltonika'), d: c('hw.teltonika', 'GPS trackers') },
  { t: c('hw.name.queclink', 'Queclink'), d: c('hw.queclink', 'GPS trackers') },
  { t: c('hw.name.jimi', 'Jimi IoT'), d: c('hw.jimi', 'GPS trackers') },
  { t: c('hw.name.gt06', 'GT06'), d: c('hw.gt06', 'Compatible devices') },
  { t: c('hw.name.traccar', 'Traccar'), d: c('hw.traccar', 'Device gateway') },
  { t: c('hw.name.fuelSensors', 'Fuel sensors'), d: c('hw.fuel', 'Level & theft alerts') },
  { t: c('hw.name.googleMaps', 'Google Maps'), d: c('hw.maps', 'Maps & addresses') },
  { t: c('hw.name.restApi', 'REST API'), d: c('hw.api', 'Connect your ERP') },
] as const;

export const FEATURE_ENTERPRISE = [
  { t: c('ent.tenant.t', 'Multi-tenant'), d: c('ent.tenant.d', 'Each company\'s data kept separate.') },
  { t: c('ent.roles.t', 'Roles & permissions'), d: c('ent.roles.d', 'Control who sees and edits each module.') },
  { t: c('ent.audit.t', 'Audit trail'), d: c('ent.audit.d', 'Changes logged with user and time.') },
  { t: c('ent.currency.t', 'Multi-currency'), d: c('ent.currency.d', 'Prices and billing in USD, AED and PKR.') },
] as const;

export const FEATURE_INDUSTRIES = [
  { label: c('ind.logistics', 'Logistics & delivery'), link: '/logistics-fleet' },
  { label: c('ind.transport', 'Transport & buses'), link: '/transportation-operations' },
  { label: c('ind.rental', 'Car rental'), link: '/vehicle-rental' },
  { label: c('ind.fleet', 'Corporate fleets'), link: '/fleet-management' },
  { label: c('ind.ev', 'Electric fleets'), link: '/electric-fleet' },
  { label: c('ind.gps', 'GPS tracking only'), link: '/gps-tracking' },
] as const;

export const FEATURE_FAQ = [
  { q: c('faq.devices.q', 'Can I use my existing GPS trackers?'), a: c('faq.devices.a', 'Yes. Teltonika, Queclink, Jimi IoT and GT06-compatible devices connect through Traccar. Tell us your model and we will confirm.') },
  { q: c('faq.modules.q', 'Do I need every module?'), a: c('faq.modules.a', 'No. Start with tracking and switch on more modules as you grow.') },
  { q: c('faq.buy.q', 'Is it a subscription or a one-time purchase?'), a: c('faq.buy.a', 'Both are possible: one-time purchase, monthly subscription or monthly rental.') },
  { q: c('faq.customers.q', 'Can my customers follow their shipment?'), a: c('faq.customers.a', 'Yes. Send a time-limited live tracking link that opens on any phone, with no login needed.') },
] as const;
