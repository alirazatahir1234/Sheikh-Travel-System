import { Injectable, inject } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';

/** The document title of a page that names none. Keep equal to `<title>` in src/index.html. */
export const APP_DEFAULT_TITLE = 'SheikhGo Nexus | Fleet Intelligence, GPS & AI';

/**
 * Angular's default strategy only writes the tab title when the new route has a `title`; any
 * other route silently keeps the previous page's. So "SheikhGo Guardian AI" stayed in the tab
 * on the sign-in page, and a title a page set by hand (report file name, invoice number, a
 * marketing page's SEO title) followed the user to the next screen.
 *
 * Here a route's own `title` still wins. When the user moves to a different path whose route
 * has none, the tab goes back to the application title. Two cases are left alone on purpose:
 *  - the first navigation: the document already carries the right title (index.html, or the
 *    prerendered marketing page's own);
 *  - a navigation that stays on the same path (query string or fragment only): a page that set
 *    its title by hand keeps it.
 * Pages that set a title themselves do it in ngOnInit, which runs after this, so theirs stands.
 */
@Injectable()
export class AppTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);
  private lastPath: string | null = null;

  override updateTitle(snapshot: RouterStateSnapshot): void {
    const path = snapshot.url.split(/[?#]/)[0];
    const firstNavigation = this.lastPath === null;
    const pathChanged = this.lastPath !== path;
    this.lastPath = path;

    const routeTitle = this.buildTitle(snapshot);
    if (routeTitle !== undefined) {
      this.title.setTitle(routeTitle);
      return;
    }
    if (!firstNavigation && pathChanged) {
      this.title.setTitle(APP_DEFAULT_TITLE);
    }
  }
}
