import { SettingsCategory } from '../models/settings.model';

/** Client-side fallback when the categories API is unavailable. Ids match backend + schema keys. */
export const SETTINGS_CATEGORIES_FALLBACK: SettingsCategory[] = [
  { id: 'General', label: 'General', icon: 'tune', description: 'Company identity, contact details and regional defaults.', isImplemented: true },
  { id: 'Tenant', label: 'Tenant', icon: 'apartment', description: 'Subscription plan, limits and tenant status.', isImplemented: true },
  { id: 'Localization', label: 'Localization', icon: 'language', description: 'Language, direction, region and number formats.', isImplemented: true },
  { id: 'Security', label: 'Security', icon: 'security', description: 'API token lifetimes. Company password, session, lockout, and IP policies are managed in Security Center.', isImplemented: true },
  { id: 'Notifications', label: 'Notifications', icon: 'notifications', description: 'Email, SMS, WhatsApp, push and alert preferences.', isImplemented: true },
  { id: 'AlertManagement', label: 'Alert & Notification Management', icon: 'sms', description: 'Tracker SIM → Customer SIM SMS alerts, automatic voice calling, customer numbers & delivery dashboard.', isImplemented: true },
  { id: 'NotificationRetention', label: 'Notification Retention', icon: 'policy', description: 'Inbox archive and permanent-delete retention policy.', isImplemented: true },
  { id: 'Documents', label: 'Documents', icon: 'description', description: 'Upload limits, extensions and document lifecycle.', isImplemented: true },
  { id: 'Workflows', label: 'Workflows', icon: 'account_tree', description: 'Approval levels, auto-approval and escalation.', isImplemented: true },
  { id: 'Numbering', label: 'Numbering', icon: 'tag', description: 'Prefixes and sequences for records.', isImplemented: true },
  { id: 'FileManagement', label: 'File Management', icon: 'folder', description: 'Storage provider, file limits and retention.', isImplemented: true },
  { id: 'Branding', label: 'Contact & Locale', icon: 'contact_mail', description: 'Public contact details, country, currency and timezone.', isImplemented: true },
  { id: 'System', label: 'System Preferences', icon: 'settings', description: 'Landing page, pagination, theme and auto-save.', isImplemented: true },
  { id: 'Integrations', label: 'Integrations', icon: 'extension', description: 'Maps, payments, GPS and government APIs.', isImplemented: true },
  { id: 'Audit', label: 'Audit & Logging', icon: 'history', description: 'App error logging. Audit write level and retention are in Security Center; browse events in Audit Center.', isImplemented: true },
  { id: 'Features', label: 'Feature Management', icon: 'toggle_on', description: 'Enable or disable platform modules.', isImplemented: true },
  { id: 'AI', label: 'AI', icon: 'smart_toy', description: 'AI provider, keys and assistant capabilities.', isImplemented: true }
];
