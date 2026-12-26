import { ErrorHandler, Injectable } from '@angular/core';

/**
 * NEW-001: After a new deploy, the browser's open tab still holds references to the old
 * `chunk-XXXXXXXX.js` files. Hitting a lazy-loaded route then throws a
 * "Failed to fetch dynamically imported module" TypeError (or ChunkLoadError on Webpack),
 * and the app silently stays on the previous page.
 *
 * We detect that one error class and reload the page exactly once per session; a sentinel in
 * sessionStorage guards against a reload loop in the rare case that the fresh index.html also
 * fails (for example a hard outage). Everything else goes to the default handler.
 */
@Injectable({ providedIn: 'root' })
export class ChunkLoadErrorHandler implements ErrorHandler {
  private static readonly SESSION_FLAG = 'stb.chunk-reload';

  handleError(error: unknown): void {
    if (this.isChunkLoadError(error) && typeof window !== 'undefined') {
      try {
        const alreadyReloaded = window.sessionStorage.getItem(ChunkLoadErrorHandler.SESSION_FLAG);
        if (!alreadyReloaded) {
          window.sessionStorage.setItem(ChunkLoadErrorHandler.SESSION_FLAG, '1');
          window.location.reload();
          return;
        }
      } catch {
        // sessionStorage can throw in private mode: fall through to the default handler.
      }
    }
    // Keep Angular's default logging for everything else.
    console.error(error);
  }

  private isChunkLoadError(error: unknown): boolean {
    if (!error) return false;
    const message = (error instanceof Error ? error.message : String((error as { message?: unknown }).message ?? error)) || '';
    const name = error instanceof Error ? error.name : '';
    return (
      name === 'ChunkLoadError' ||
      /Loading chunk [^ ]+ failed/i.test(message) ||
      /Failed to fetch dynamically imported module/i.test(message) ||
      /Importing a module script failed/i.test(message)
    );
  }
}
