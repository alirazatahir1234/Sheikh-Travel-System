import { Pipe, PipeTransform } from '@angular/core';
import { AttentionSeverity, AttentionSource, TaskStatus, WorkOrderStage } from './service.models';

/**
 * Money in the company's currency, as the API sends it (never a hard-coded one). No code → plain number.
 * Whole amounts drop the decimals: "PKR 19,000", "PKR 6.80".
 */
export function money(amount: number | null | undefined, currencyCode: string | null | undefined, opts: { compact?: boolean } = {}): string {
  if (amount == null || Number.isNaN(amount)) return '—';
  const code = (currencyCode ?? '').trim().toUpperCase();
  const whole = Math.abs(amount - Math.round(amount)) < 0.005;
  if (opts.compact && Math.abs(amount) >= 1000) {
    const k = amount / 1000;
    const text = `${k.toLocaleString('en-US', { maximumFractionDigits: k >= 100 ? 0 : 1 })}k`;
    return code ? `${code} ${text}` : text;
  }
  const text = amount.toLocaleString('en-US', { minimumFractionDigits: whole ? 0 : 2, maximumFractionDigits: whole ? 0 : 2 });
  return code ? `${code} ${text}` : text;
}

@Pipe({ name: 'money', standalone: true })
export class MoneyPipe implements PipeTransform {
  transform(amount: number | null | undefined, currencyCode: string | null | undefined, compact = false): string {
    return money(amount, currencyCode, { compact });
  }
}

export interface Tone { fg: string; bg: string; }

export const STAGE_LABEL: Record<WorkOrderStage, string> = {
  Requested: 'Requested', Approved: 'Approved', Scheduled: 'Scheduled', InShop: 'In shop', QaCheck: 'QA check', Closed: 'Closed', Cancelled: 'Cancelled',
};

export const STAGE_TONE: Record<WorkOrderStage, Tone> = {
  Requested: { fg: '#92400E', bg: '#FEF3C7' },
  Approved: { fg: '#1D4ED8', bg: '#DBEAFE' },
  Scheduled: { fg: '#1D4ED8', bg: '#DBEAFE' },
  InShop: { fg: '#6D28D9', bg: '#EDE9FE' },
  QaCheck: { fg: '#0E3D3A', bg: '#E6F5F3' },
  Closed: { fg: '#166534', bg: '#DCFCE7' },
  Cancelled: { fg: '#475569', bg: '#E2E8F0' },
};

/** The gate in front of each stage, as one line (design screen 4). */
export const STAGE_GATE: Record<WorkOrderStage, string> = {
  Requested: 'Issue, vehicle, priority',
  Approved: 'Estimate within approver limit',
  Scheduled: 'Workshop, slot, trips moved',
  InShop: 'Technician, odometer in, photos',
  QaCheck: 'Lines posted, odometer out',
  Closed: 'Road test, checklist, invoice',
  Cancelled: '',
};

export const SOURCE_LABEL: Record<AttentionSource, string> = {
  FaultCode: 'Fault code', Prediction: 'AI prediction', Inspection: 'Inspection', PmDue: 'PM due', DriverReport: 'Driver report', Request: 'Request',
};

export const SOURCE_TONE: Record<AttentionSource, Tone> = {
  FaultCode: { fg: '#991B1B', bg: '#FEE2E2' },
  Prediction: { fg: '#5B3DB5', bg: '#EFE9FD' },
  Inspection: { fg: '#92400E', bg: '#FEF3C7' },
  PmDue: { fg: '#1D4ED8', bg: '#DBEAFE' },
  DriverReport: { fg: '#33433F', bg: '#EEF2F1' },
  Request: { fg: '#33433F', bg: '#EEF2F1' },
};

/** Critical is the only filled badge; the rest are tints. All pairs pass 4.5:1. */
export const SEVERITY_TONE: Record<AttentionSeverity, Tone> = {
  Critical: { fg: '#FFFFFF', bg: '#B42318' },
  High: { fg: '#991B1B', bg: '#FEE2E2' },
  Medium: { fg: '#92400E', bg: '#FEF3C7' },
  Low: { fg: '#33433F', bg: '#EEF2F1' },
};

export const TASK_TONE: Record<TaskStatus, Tone & { label: string }> = {
  Overdue: { fg: '#991B1B', bg: '#FEE2E2', label: 'Overdue' },
  DueSoon: { fg: '#92400E', bg: '#FEF3C7', label: 'Due soon' },
  Upcoming: { fg: '#166534', bg: '#DCFCE7', label: 'OK' },
};

/** "2 h", "3 d", "just now" — the queue's age column. */
export function age(iso: string | null | undefined, now = Date.now()): string {
  if (!iso) return '—';
  const min = Math.max(0, Math.round((now - new Date(iso).getTime()) / 60_000));
  if (min < 2) return 'just now';
  if (min < 60) return `${min} min`;
  const h = Math.round(min / 60);
  if (h < 24) return `${h} h`;
  return `${Math.round(h / 24)} d`;
}

/** Budget use as a percentage for the spend KPI; null without a budget. */
export function budgetPct(spend: number, budget: number | null | undefined): number | null {
  return budget && budget > 0 ? Math.round((100 * spend) / budget) : null;
}

/** Share of the largest value, for the spend-by-system bars. */
export function barPct(value: number, max: number): number {
  return max > 0 ? Math.max(2, Math.round((100 * value) / max)) : 0;
}

/** Odometer in km text. */
export function kmText(n: number | null | undefined): string {
  return n == null ? '—' : `${Math.round(n).toLocaleString('en-US')} km`;
}
