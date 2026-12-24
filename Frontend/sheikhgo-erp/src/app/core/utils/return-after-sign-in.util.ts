/**
 * Where to go after signing in, for a page that is opened by scanning a printed code. Only cargo codes are
 * remembered, and only for this browser tab, so a crafted link cannot send anybody to another address.
 */
const KEY = 'sheikhgo.return-after-sign-in';
const ALLOWED = /^\/cargo\/q\/[A-Za-z0-9_-]{1,64}(\?p=\d{1,5})?$/;

export function rememberReturn(url: string): void {
  if (!ALLOWED.test(url)) return;
  try { sessionStorage.setItem(KEY, url); } catch { /* private window: the home page opens instead */ }
}

/** The remembered address, once; null when there is none. */
export function takeReturn(): string | null {
  try {
    const url = sessionStorage.getItem(KEY);
    sessionStorage.removeItem(KEY);
    return url && ALLOWED.test(url) ? url : null;
  } catch { return null; }
}
