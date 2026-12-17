/**
 * How a currency is written in front of an amount. The owner's choice (SG-47, 2026-12-17): Pakistani
 * rupees read "Rs. 17,000"; every other currency keeps its ISO code ("AED 1,200"). One place, so
 * every formatter agrees.
 */
export const CURRENCY_LABELS: Readonly<Record<string, string>> = { PKR: 'Rs.' };

/** "Rs." for PKR, otherwise the upper-case ISO code; empty when there is no code. */
export function currencyLabel(code: string | null | undefined): string {
  const iso = (code ?? '').trim().toUpperCase();
  return CURRENCY_LABELS[iso] ?? iso;
}

/** Swaps an ISO code written by Intl ("PKR 1,000", "-PKR 1,000") for its label. */
export function relabelCurrency(text: string, code: string | null | undefined): string {
  const iso = (code ?? '').trim().toUpperCase();
  const label = CURRENCY_LABELS[iso];
  return label && iso ? text.replace(new RegExp(`\\b${iso}\\b`), label) : text;
}
