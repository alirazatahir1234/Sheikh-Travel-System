import { HttpErrorResponse } from '@angular/common/http';
import { currencyLabel } from '../utils/currency-label';
import {
  CurrencyAmount, PlanVersion, SUBSCRIPTION_BLOCK_CODES, SUBSCRIPTION_STATUSES, SubscriptionBlockCode,
  SubscriptionKpis, SubscriptionStatus
} from './subscription.models';

/** Design tokens of the status chips (design page 19): text colour on background colour. */
export interface StatusToken { label: string; text: string; background: string; dot: string; }

export const STATUS_TOKENS: Record<SubscriptionStatus, StatusToken> = {
  Pending: { label: 'Pending', text: '#475569', background: '#F8FAFC', dot: '#64748B' },
  Trial: { label: 'Trial', text: '#1D4ED8', background: '#EFF6FF', dot: '#1D4ED8' },
  Active: { label: 'Active', text: '#15803D', background: '#F0FDF4', dot: '#15803D' },
  PastDue: { label: 'Past due', text: '#B45309', background: '#FFFBEB', dot: '#D97706' },
  Restricted: { label: 'Restricted', text: '#C2410C', background: '#FFF7ED', dot: '#EA580C' },
  Suspended: { label: 'Suspended', text: '#B91C1C', background: '#FEF2F2', dot: '#DC2626' },
  Cancelled: { label: 'Cancelled', text: '#6D28D9', background: '#F5F3FF', dot: '#6D28D9' },
  Expired: { label: 'Expired', text: '#475569', background: '#F1F5F9', dot: '#475569' },
  Terminated: { label: 'Terminated', text: '#FFFFFF', background: '#1E293B', dot: '#FFFFFF' }
};

export function statusToken(status: string | null | undefined): StatusToken {
  return STATUS_TOKENS[status as SubscriptionStatus] ?? STATUS_TOKENS.Pending;
}

/** Currencies that are written without decimals (same list as the API's SubscriptionPricing). */
const ZERO_DECIMAL = new Set(['PKR', 'JPY', 'KRW', 'VND', 'IDR', 'CLP', 'HUF', 'UGX']);

/**
 * "Rs. 165,000", "AED 1,200.00": the currency's label (currency-label.ts) and the amount; never an
 * assumed currency. <paramref name="fractionDigits"/> overrides the currency's usual decimals.
 */
export function formatMoney(
  amount: number | null | undefined, currencyCode: string | null | undefined, fractionDigits?: number
): string {
  if (amount === null || amount === undefined || Number.isNaN(amount)) return '—';
  const code = (currencyCode || '').trim().toUpperCase();
  const digits = fractionDigits ?? (ZERO_DECIMAL.has(code) ? 0 : 2);
  const text = formatNumber(Math.abs(amount), digits);
  const sign = amount < 0 ? '− ' : '';
  const label = currencyLabel(code);
  return label ? `${sign}${label} ${text}` : `${sign}${text}`;
}

/**
 * A reporting figure (MRR) keeps its paise: 17,000 a year is "Rs. 1,416.67" a month, while whole
 * amounts stay whole ("Rs. 17,000").
 */
export function formatReportingMoney(amount: number | null | undefined, currencyCode: string | null | undefined): string {
  if (amount === null || amount === undefined || Number.isNaN(amount)) return '—';
  return formatMoney(amount, currencyCode, Number.isInteger(Math.round(amount * 100) / 100) ? undefined : 2);
}

export function formatNumber(value: number, fractionDigits = 0): string {
  return value.toLocaleString('en-US', { minimumFractionDigits: fractionDigits, maximumFractionDigits: fractionDigits });
}

/** One line for a list of per-currency totals: "Rs. 261,875 · USD 60.00". */
export function formatAmounts(amounts: readonly CurrencyAmount[] | null | undefined): string {
  if (!amounts?.length) return '—';
  return amounts.map(a => formatMoney(a.amount, a.currencyCode)).join(' · ');
}

/** Per-currency reporting totals (MRR, ARR) with their paise: "Rs. 14,166.67 · AED 100". */
export function formatReportingAmounts(amounts: readonly CurrencyAmount[] | null | undefined): string {
  if (!amounts?.length) return '—';
  return amounts.map(a => formatReportingMoney(a.amount, a.currencyCode)).join(' · ');
}

/** What a company on a plan version is billed for a given number of licensed devices. */
export interface PlanQuote {
  currencyCode: string;
  unitPriceMonthly: number;
  minUnits: number;
  /** Vehicles billed: the plan's minimum or the licensed devices, whichever is larger. */
  billedUnits: number;
  /** A flat plan costs the same whatever the number of vehicles. */
  flat: boolean;
  monthly: number;
  yearly: number;
  yearlyDiscountPct: number;
  /** The plan has its own yearly price (SG-47): the year costs exactly that, no discount on top. */
  yearlyExact: boolean;
  trialDays: number;
  offerMonthly: boolean;
  offerYearly: boolean;
}

/**
 * The price of a plan version for `licensedUnits` devices, by the API's rules
 * (SubscriptionPricing.BillableUnits and PeriodAmount): the total is rounded once.
 */
export function quotePlanVersion(version: PlanVersion, licensedUnits: number | null | undefined): PlanQuote {
  const licensed = Number.isFinite(Number(licensedUnits)) ? Math.floor(Number(licensedUnits)) : 0;
  const billedUnits = Math.max(1, version.minUnits || 0, licensed);
  const flat = version.pricingModel === 'Flat';
  const priced = flat ? 1 : billedUnits;
  const yearlyDiscountPct = version.yearlyDiscountPct || 0;
  const yearlyExact = (version.priceYearly ?? 0) > 0;
  const factor = ZERO_DECIMAL.has((version.currencyCode || '').trim().toUpperCase()) ? 1 : 100;
  const round = (amount: number) => Math.round(amount * factor) / factor;
  return {
    currencyCode: version.currencyCode,
    unitPriceMonthly: version.unitPriceMonthly,
    minUnits: version.minUnits || 0,
    billedUnits,
    flat,
    monthly: round(version.unitPriceMonthly * priced),
    yearly: yearlyExact
      ? round((version.priceYearly as number) * priced)
      : round(version.unitPriceMonthly * 12 * (1 - yearlyDiscountPct / 100) * priced),
    yearlyDiscountPct: yearlyExact ? 0 : yearlyDiscountPct,
    yearlyExact,
    trialDays: version.trialDays || 0,
    offerMonthly: version.offerMonthly !== false,
    offerYearly: version.offerYearly !== false
  };
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/**
 * A calendar date ("2026-12-02") as "2 Dec" or "2 Dec 2026". The API sends subscription dates
 * as calendar dates in the company's own timezone, so they are never shifted here.
 */
export function formatDay(iso: string | null | undefined, withYear = false): string {
  const parts = parseDay(iso);
  if (!parts) return '—';
  const [y, m, d] = parts;
  return withYear ? `${d} ${MONTHS[m - 1]} ${y}` : `${d} ${MONTHS[m - 1]}`;
}

function parseDay(iso: string | null | undefined): [number, number, number] | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec((iso || '').trim());
  if (!match) return null;
  return [Number(match[1]), Number(match[2]), Number(match[3])];
}

/** Whole days from one calendar date to another (positive when `to` is later). */
export function daysBetween(from: string | null | undefined, to: string | null | undefined): number | null {
  const a = parseDay(from);
  const b = parseDay(to);
  if (!a || !b) return null;
  return Math.round((Date.UTC(b[0], b[1] - 1, b[2]) - Date.UTC(a[0], a[1] - 1, a[2])) / 86_400_000);
}

/** "in 4 days", "today", "11 days ago". */
export function relativeDays(today: string | null | undefined, date: string | null | undefined): string {
  const days = daysBetween(today, date);
  if (days === null) return '';
  if (days === 0) return 'today';
  const n = Math.abs(days);
  const unit = n === 1 ? 'day' : 'days';
  return days > 0 ? `in ${n} ${unit}` : `${n} ${unit} ago`;
}

/** Adds days to a calendar date and returns a calendar date. */
export function addDays(iso: string, days: number): string {
  const parts = parseDay(iso);
  if (!parts) return iso;
  const date = new Date(Date.UTC(parts[0], parts[1] - 1, parts[2] + days));
  return date.toISOString().slice(0, 10);
}

/** The nine status counters of the overview; they must add up to `total`. */
export function statusCounterSum(kpis: SubscriptionKpis): number {
  return kpis.pending + kpis.trial + kpis.active + kpis.pastDue + kpis.restricted
    + kpis.suspended + kpis.cancelled + kpis.expired + kpis.terminated;
}

export function statusCount(kpis: SubscriptionKpis, status: SubscriptionStatus): number {
  switch (status) {
    case 'Pending': return kpis.pending;
    case 'Trial': return kpis.trial;
    case 'Active': return kpis.active;
    case 'PastDue': return kpis.pastDue;
    case 'Restricted': return kpis.restricted;
    case 'Suspended': return kpis.suspended;
    case 'Cancelled': return kpis.cancelled;
    case 'Expired': return kpis.expired;
    case 'Terminated': return kpis.terminated;
  }
}

export function isSubscriptionStatus(value: unknown): value is SubscriptionStatus {
  return typeof value === 'string' && (SUBSCRIPTION_STATUSES as readonly string[]).includes(value);
}

/** What a 402 answer says, read from its problem+json body. */
export interface SubscriptionProblem {
  code: SubscriptionBlockCode;
  title: string;
  detail: string;
  subscriptionStatus: SubscriptionStatus | null;
  suspendsOn: string | null;
}

/** Null when the error is not one of the subscription's 402 answers. */
export function readSubscriptionProblem(error: unknown): SubscriptionProblem | null {
  if (!(error instanceof HttpErrorResponse) || error.status !== 402) return null;
  const body = error.error as Record<string, unknown> | null;
  if (!body || typeof body !== 'object') return null;
  const code = String(body['code'] ?? '');
  if (!(SUBSCRIPTION_BLOCK_CODES as readonly string[]).includes(code)) return null;
  const status = body['subscriptionStatus'];
  return {
    code: code as SubscriptionBlockCode,
    title: String(body['title'] ?? ''),
    detail: String(body['detail'] ?? body['message'] ?? body['title'] ?? ''),
    subscriptionStatus: isSubscriptionStatus(status) ? status : null,
    suspendsOn: typeof body['suspendsOn'] === 'string' ? (body['suspendsOn'] as string) : null
  };
}

/** True when the API refused the call because the company's plan does not include the module. */
export function isModuleNotLicensed(error: unknown): boolean {
  return readSubscriptionProblem(error)?.code === 'MODULE_NOT_LICENSED';
}

/** The message of a failed call, in the order the API offers it. */
export function subscriptionErrorMessage(error: unknown, fallback = 'The change could not be saved.'): string {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 409) {
      return 'Someone else changed this subscription while you had it open. Reload and try again.';
    }
    const body = error.error as Record<string, unknown> | string | null;
    if (body && typeof body === 'object') {
      const errors = body['errors'];
      if (Array.isArray(errors) && errors.length) return errors.map(String).join(' ');
      const text = body['message'] ?? body['detail'] ?? body['title'];
      if (typeof text === 'string' && text.trim()) return text;
    }
    if (typeof body === 'string' && body.trim() && body.length < 300) return body;
  }
  return fallback;
}

/** Percentage of a limit in use, 0–100; null when the limit is unlimited or unknown. */
export function usagePercent(used: number | null | undefined, limit: number | null | undefined): number | null {
  if (limit === null || limit === undefined || used === null || used === undefined) return null;
  if (limit <= 0) return used > 0 ? 100 : 0;
  return Math.max(0, Math.min(100, Math.round((used / limit) * 100)));
}

export const CYCLE_LABEL: Record<string, string> = { Monthly: 'month', Quarterly: 'quarter', Yearly: 'year' };
