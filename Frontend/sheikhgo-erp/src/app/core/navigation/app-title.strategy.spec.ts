import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { Router, TitleStrategy, provideRouter } from '@angular/router';
import { APP_DEFAULT_TITLE, AppTitleStrategy } from './app-title.strategy';

@Component({ standalone: true, template: '' })
class BlankPage {}

/** QA R3-UX-01: the tab said "SheikhGo Guardian AI" on the sign-in page. */
describe('AppTitleStrategy', () => {
  let router: Router;
  let title: Title;
  let titleBefore: string;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'guardian-ai', component: BlankPage, title: 'SheikhGo Guardian AI' },
          { path: 'auth/login', component: BlankPage, title: 'Sign in | SheikhGo Nexus' },
          { path: 'platform/access-control', component: BlankPage },
          { path: 'report', component: BlankPage },
          { path: 'dashboard', component: BlankPage }
        ]),
        { provide: TitleStrategy, useClass: AppTitleStrategy }
      ]
    });
    router = TestBed.inject(Router);
    title = TestBed.inject(Title);
    titleBefore = title.getTitle();
  });

  afterEach(() => title.setTitle(titleBefore));

  it('a route title does not follow the user to a page that has none', async () => {
    await router.navigateByUrl('/guardian-ai');
    expect(title.getTitle()).toBe('SheikhGo Guardian AI');

    await router.navigateByUrl('/platform/access-control?tab=roles');

    expect(title.getTitle()).toBe(APP_DEFAULT_TITLE);
  });

  it('the sign-in page gets its own title after a titled page', async () => {
    await router.navigateByUrl('/guardian-ai');

    await router.navigateByUrl('/auth/login');

    expect(title.getTitle()).toBe('Sign in | SheikhGo Nexus');
  });

  it('a title a page set by hand does not leak to the next page', async () => {
    await router.navigateByUrl('/dashboard');
    await router.navigateByUrl('/report');
    title.setTitle('LEA-1234 activity 01 Jan - 07 Jan');

    await router.navigateByUrl('/dashboard');

    expect(title.getTitle()).toBe(APP_DEFAULT_TITLE);
  });

  it('a title a page set by hand survives a query-string change on the same page', async () => {
    await router.navigateByUrl('/dashboard');
    await router.navigateByUrl('/report');
    title.setTitle('LEA-1234 activity 01 Jan - 07 Jan');

    await router.navigateByUrl('/report?from=2026-01-01#summary');

    expect(title.getTitle()).toBe('LEA-1234 activity 01 Jan - 07 Jan');
  });

  it('the first navigation leaves the document title alone (prerendered pages carry their own)', async () => {
    title.setTitle('Fleet Management Software | SheikhGo');

    await router.navigateByUrl('/dashboard');

    expect(title.getTitle()).toBe('Fleet Management Software | SheikhGo');
  });
});
