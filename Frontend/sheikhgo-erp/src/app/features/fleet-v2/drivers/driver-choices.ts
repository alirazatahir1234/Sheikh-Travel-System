import { DriverStatus } from '../../../core/models/driver.model';

/** The old driver form's lists. */
export const DRIVER_NATIONALITIES: readonly string[] = [
  'United Arab Emirates', 'Pakistan', 'India', 'Bangladesh', 'Philippines', 'Egypt', 'Jordan', 'Lebanon', 'Syria', 'Sudan', 'Nepal',
  'Sri Lanka', 'United Kingdom', 'United States', 'Other',
];
export const DRIVER_GENDERS: readonly string[] = ['Male', 'Female', 'Other'];

/** ERP DriverStatus values a person may set on the profile (On trip is set by the system). */
export const SETTABLE_DRIVER_STATUSES: { value: number; label: string }[] = [
  { value: DriverStatus.Available, label: 'Available' },
  { value: DriverStatus.OffDuty, label: 'Off duty' },
  { value: DriverStatus.OnLeave, label: 'On leave' },
  { value: DriverStatus.Suspended, label: 'Suspended' },
];
