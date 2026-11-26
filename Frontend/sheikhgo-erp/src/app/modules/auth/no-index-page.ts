import { inject } from '@angular/core';
import { Meta } from '@angular/platform-browser';

/**
 * Keeps a sign-in page out of search results. Call it from a constructor (injection context).
 * vercel.json also sends X-Robots-Tag on /auth/*, and public/robots.txt must not block /auth/:
 * a crawler that is not allowed to fetch the page never sees either signal.
 */
export function noIndexThisPage(): void {
  inject(Meta).updateTag({ name: 'robots', content: 'noindex,nofollow' });
}
