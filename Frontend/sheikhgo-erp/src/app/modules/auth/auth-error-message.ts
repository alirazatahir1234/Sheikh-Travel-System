/**
 * What the sign-in pages show when a request fails.
 *
 * The API's own message wins when it sent one (wrong password, locked account, expired link).
 * A rate limit (429), an unreachable server (status 0) and a server fault (5xx) arrive without
 * a JSON body, and Angular's own text for those ("Http failure response for https://…: 429 Too
 * Many Requests") names the API address and tells the person nothing they can act on.
 */
export function authErrorMessage(err: unknown, fallback: string): string {
  const source = (err ?? {}) as {
    status?: unknown;
    error?: unknown;
    message?: unknown;
    headers?: { get?: (name: string) => string | null } | null;
  };
  const isHttpFailure = typeof source.status === 'number';
  const status = isHttpFailure ? (source.status as number) : -1;

  if (status === 429) {
    return `Too many attempts. Please wait ${retryAfterText(source.headers)} and try again.`;
  }

  const body = source.error;
  if (body && typeof body === 'object') {
    const record = body as Record<string, unknown>;
    const serverMessage = record['message'] ?? record['Message'];
    if (typeof serverMessage === 'string' && serverMessage.trim()) return serverMessage.trim();
  }

  if (status === 0) {
    return 'Cannot reach the server. Check your internet connection and try again.';
  }
  if (status >= 500) {
    return 'The server could not handle the request. Please try again in a moment.';
  }
  // Not an HTTP failure (for example a reply the app could not read): its own text is usable.
  if (!isHttpFailure && typeof source.message === 'string' && source.message.trim()) {
    return source.message.trim();
  }
  return fallback;
}

/**
 * The API's auth limit is a one-minute window and it sends Retry-After in seconds. The header
 * is only readable when the API is same-origin or exposes it, so "a minute" is the fallback.
 */
function retryAfterText(headers: { get?: (name: string) => string | null } | null | undefined): string {
  let raw: string | null = null;
  try {
    raw = headers?.get?.('Retry-After') ?? null;
  } catch {
    raw = null;
  }
  const seconds = raw != null && /^\d+$/.test(raw.trim()) ? Number(raw.trim()) : NaN;
  if (!Number.isFinite(seconds) || seconds <= 0 || seconds > 3600) return 'a minute';
  if (seconds < 60) return seconds === 1 ? '1 second' : `${seconds} seconds`;
  const minutes = Math.ceil(seconds / 60);
  return minutes === 1 ? 'a minute' : `${minutes} minutes`;
}
