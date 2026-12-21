/**
 * Prerender entry: SSR has no DOM / Storage. Instead of guarding every
 * localStorage/sessionStorage read in the app with isPlatformBrowser, install
 * no-op Storage shims on globalThis before Angular bootstraps so client code
 * can call .getItem / .setItem freely during prerender without crashing. These
 * writes are discarded; the resulting HTML is intentionally logged-out.
 */
class MemoryStorage {
  private readonly store = new Map<string, string>();
  get length(): number { return this.store.size; }
  clear(): void { this.store.clear(); }
  getItem(key: string): string | null { return this.store.has(key) ? this.store.get(key)! : null; }
  key(i: number): string | null { return Array.from(this.store.keys())[i] ?? null; }
  removeItem(key: string): void { this.store.delete(key); }
  setItem(key: string, value: string): void { this.store.set(key, String(value)); }
}

const g = globalThis as typeof globalThis & {
  localStorage?: Storage;
  sessionStorage?: Storage;
};

function needsShim(s: unknown): boolean {
  return !s || typeof (s as Storage).getItem !== 'function';
}

if (needsShim(g.localStorage)) {
  g.localStorage = new MemoryStorage() as unknown as Storage;
}
if (needsShim(g.sessionStorage)) {
  g.sessionStorage = new MemoryStorage() as unknown as Storage;
}

import { AppServerModule } from './app/app.server.module';

export default AppServerModule;
