import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/**
 * Customer form rules. They mirror the API (CustomerFieldRules / CustomerIdentityNumber in the
 * backend), which is the source of truth: the form only shows the same answer before saving.
 * Every length is the size of the matching Customers column.
 */
export const CUSTOMER_LIMITS = {
  fullName: 100,
  fatherOrHusbandName: 200,
  phone: 20,
  email: 200,
  address: 500,
  gender: 20,
  nationality: 120,
  identityNumberMin: 5,
  identityNumberMax: 20,
  identityNumberMinDigitsWhenNumeric: 7,
  phoneMinDigits: 7,
  phoneMaxDigits: 15
} as const;

const CNIC_DIGITS = 13;

function collapseSpaces(raw: unknown): string {
  return String(raw ?? '').trim().split(/\s+/).filter(Boolean).join(' ');
}

function digitsOf(raw: unknown): string {
  return String(raw ?? '').replace(/[^0-9]/g, '');
}

// ---------------------------------------------------------------- identity number (CNIC)

/** Empty (the field is optional), a 13-digit CNIC, or a passport / foreign ID number. */
export function isValidCustomerIdentityNumber(raw: unknown): boolean {
  const value = collapseSpaces(raw);
  if (!value) return true;
  if (value.length < CUSTOMER_LIMITS.identityNumberMin || value.length > CUSTOMER_LIMITS.identityNumberMax) {
    return false;
  }
  if (!/^[\p{L}0-9 -]+$/u.test(value)) return false;

  const digits = digitsOf(value).length;
  if (digits === 0) return false;
  return /\p{L}/u.test(value) || digits >= CUSTOMER_LIMITS.identityNumberMinDigitsWhenNumeric;
}

/**
 * The value the API stores: null when empty, 12345-1234567-1 for a CNIC typed bare or in its
 * own 5-7-1 grouping, otherwise the trimmed value as entered.
 */
export function normalizeCustomerIdentityNumber(raw: unknown): string | null {
  const value = collapseSpaces(raw);
  if (!value) return null;
  if (/^[0-9]{13}$/.test(value) || /^[0-9]{5}[- ][0-9]{7}[- ][0-9]$/.test(value)) {
    const d = digitsOf(value);
    return `${d.slice(0, 5)}-${d.slice(5, 12)}-${d.slice(12)}`;
  }
  return value;
}

/**
 * A valid number made only of digits that is not 13 digits long: it is kept as a passport or
 * foreign ID, but on a form where most customers have a CNIC it is worth a second look.
 */
export function isNumericForeignIdentityNumber(raw: unknown): boolean {
  const value = collapseSpaces(raw);
  if (!value || !isValidCustomerIdentityNumber(value)) return false;
  return /^[0-9 -]+$/.test(value) && digitsOf(value).length !== CNIC_DIGITS;
}

export function customerIdentityNumberValidator(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null =>
    isValidCustomerIdentityNumber(control.value) ? null : { identityNumber: true };
}

// ---------------------------------------------------------------- phone

/** Digits with an optional leading +, spaces, dashes and brackets; 7 to 15 digits. */
export function isValidCustomerPhone(raw: unknown): boolean {
  const value = String(raw ?? '').trim();
  if (!/^\+?[0-9 \-()]+$/.test(value)) return false;
  const digits = digitsOf(value).length;
  return digits >= CUSTOMER_LIMITS.phoneMinDigits && digits <= CUSTOMER_LIMITS.phoneMaxDigits;
}

export function customerPhoneValidator(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    // An empty phone is the `required` validator's message, not this one's.
    if (!String(control.value ?? '').trim()) return null;
    return isValidCustomerPhone(control.value) ? null : { phone: true };
  };
}

// ---------------------------------------------------------------- names, nationality, address

/** Names and nationality: no angle brackets, no control characters (tab, line break). */
export function plainTextValidator(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null =>
    /[<>\p{Cc}]/u.test(String(control.value ?? '')) ? { plainText: true } : null;
}

/** An address may run over several lines; any other control character is refused. */
export function addressTextValidator(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null =>
    /[^\P{Cc}\r\n\t]/u.test(String(control.value ?? '')) ? { controlChars: true } : null;
}

// ---------------------------------------------------------------- values saved before these rules

/** Letters and digits only, the way the API compares two identity numbers. */
export function identityNumberKey(raw: unknown): string {
  return String(raw ?? '').replace(/[- ]/g, '');
}

function trimmedKey(raw: unknown): string {
  return String(raw ?? '').trim();
}

/**
 * Skips a format rule while the field still holds the value stored for the customer being
 * edited (same as the API's CustomerFieldRules on update). Rows saved before these rules, or by
 * WhatsApp and old forms, must stay editable without retyping a field nobody touched. `stored`
 * returns undefined when there is no stored customer (a new one): then the rule always runs.
 */
export function unlessStoredValue(
  validator: ValidatorFn,
  stored: () => string | null | undefined,
  key: (raw: unknown) => string = trimmedKey
): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const original = stored();
    if (original !== undefined && key(control.value) === key(original)) return null;
    return validator(control);
  };
}

// ---------------------------------------------------------------- possible duplicates

/**
 * What to search the customer list for when looking for the same phone: its last seven digits.
 * A number is stored as it was typed (0300…, +92300…, 92300…), and the tail is the part every
 * form of it shares. Null when the phone is not valid yet.
 */
export function phoneLookupTerm(raw: unknown): string | null {
  return isValidCustomerPhone(raw) ? digitsOf(raw).slice(-7) : null;
}

/** The same number whatever its prefix: 0300 1234567, +92 300 1234567 and 923001234567 match. */
export function isSamePhone(a: unknown, b: unknown): boolean {
  const da = digitsOf(a);
  const db = digitsOf(b);
  if (!da || !db) return false;
  if (da.length >= 9 && db.length >= 9) return da.slice(-9) === db.slice(-9);
  return da === db;
}

export function isSameEmail(a: unknown, b: unknown): boolean {
  const ea = String(a ?? '').trim().toLowerCase();
  const eb = String(b ?? '').trim().toLowerCase();
  return !!ea && ea === eb;
}
