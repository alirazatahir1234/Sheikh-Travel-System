/**
 * Full address of a customer tracking page (`/t/{token}`).
 *
 * The API serves that page itself, so the path belongs to the API's address. The ERP is hosted
 * elsewhere: prefixing `window.location.origin` gave customers the marketing site instead.
 */
export function publicTrackingUrl(publicPath: string, apiUrl: string, pageOrigin: string): string {
  if (/^https?:\/\//i.test(publicPath)) return publicPath;
  const path = publicPath.startsWith('/') ? publicPath : `/${publicPath}`;
  return `${new URL(apiUrl, pageOrigin).origin}${path}`;
}
