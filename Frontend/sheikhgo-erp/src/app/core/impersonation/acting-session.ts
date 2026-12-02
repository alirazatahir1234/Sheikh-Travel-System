import { InjectionToken } from '@angular/core';
import { LoginResponse } from '../models/auth.model';

/**
 * "Act as": a read-only view of one company user, in this browser tab only.
 *
 * The token sits in sessionStorage so it stays in the tab and the operator's own cookie session is
 * not touched. This is a deliberate exception to SG-54: the token is view-only and lasts 30 minutes.
 */
export interface ActingSession {
  token: string;
  expiresAtUtc: string;
  tenantName: string;
  user: LoginResponse;
  /** Where "Exit" goes back to. */
  returnUrl: string;
}

const KEY = 'sg_acting_session';

/** undefined = not read yet. Who this page is acting as never changes without a reload. */
let current: ActingSession | null | undefined;

export function actingSession(): ActingSession | null {
  if (current === undefined) {
    current = readStored();
  }
  return current;
}

/** Takes effect on the next page load. */
export function storeActingSession(session: ActingSession): void {
  sessionStorage.setItem(KEY, JSON.stringify(session));
}

/** Takes effect on the next page load: until then this page keeps acting, never as the operator. */
export function clearActingSession(): void {
  sessionStorage.removeItem(KEY);
}

/** Tests only: forget what this "page" read. */
export function forgetActingSession(): void {
  current = undefined;
}

function readStored(): ActingSession | null {
  try {
    const raw = sessionStorage.getItem(KEY);
    if (!raw) return null;
    const session = JSON.parse(raw) as ActingSession;
    // Over before the page started: nothing has been sent yet, so the operator view is safe.
    if (!session?.token || !session.user || !(Date.parse(session.expiresAtUtc) > Date.now())) {
      sessionStorage.removeItem(KEY);
      return null;
    }
    return session;
  } catch {
    return null;
  }
}

/** A full page load, so nothing cached for one identity is shown under another. */
export const LOAD_PAGE = new InjectionToken<(url: string) => void>('LOAD_PAGE', {
  providedIn: 'root',
  factory: () => (url: string) => window.location.assign(url)
});
