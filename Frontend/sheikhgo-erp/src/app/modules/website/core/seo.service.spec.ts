import { TestBed } from '@angular/core/testing';
import { Meta } from '@angular/platform-browser';
import { WebsiteSeoService } from './seo.service';

describe('WebsiteSeoService robots tag', () => {
  let seo: WebsiteSeoService;
  let meta: Meta;
  const robots = () => meta.getTag('name="robots"')?.content;

  beforeEach(() => {
    TestBed.configureTestingModule({});
    seo = TestBed.inject(WebsiteSeoService);
    meta = TestBed.inject(Meta);
  });

  afterEach(() => meta.removeTag('name="robots"'));

  it('marks a marketing page index,follow by default', () => {
    seo.set('Features', 'Fleet features', '/features');
    expect(robots()).toBe('index,follow');
  });

  it('marks a noindex page noindex,follow', () => {
    seo.setPage({ title: 'Page not found', description: 'Missing page', noindex: true });
    expect(robots()).toBe('noindex,follow');
  });

  it('goes back to index,follow on the next normal page', () => {
    seo.setPage({ title: 'Page not found', description: 'Missing page', noindex: true });
    seo.set('Pricing', 'Plans and prices', '/pricing');
    expect(robots()).toBe('index,follow');
  });
});

describe('WebsiteSeoService JSON-LD', () => {
  let seo: WebsiteSeoService;
  const block = (id: string) => document.head.querySelector(`script[data-ws-json-ld="${id}"]`);
  const jsonLd = (id: string) => {
    const el = block(id);
    return el ? JSON.parse(el.textContent ?? '') : null;
  };

  beforeEach(() => {
    TestBed.configureTestingModule({});
    seo = TestBed.inject(WebsiteSeoService);
  });

  afterEach(() => document.head.querySelectorAll('script[data-ws-json-ld]').forEach(el => el.remove()));

  it('adds a Home → page breadcrumb on inner pages', () => {
    seo.set('Features', 'Fleet features', '/features');

    const crumbs = jsonLd('breadcrumb');
    expect(block('breadcrumb')?.getAttribute('type')).toBe('application/ld+json');
    expect(crumbs['@type']).toBe('BreadcrumbList');
    expect(crumbs.itemListElement.map((i: { name: string }) => i.name)).toEqual(['Home', 'Features']);
    expect(crumbs.itemListElement[1].item).toBe('https://www.sheikhgo.com/features');
  });

  it('adds no breadcrumb on the home page or a noindex page', () => {
    seo.set('Home', 'Home page', '/');
    expect(block('breadcrumb')).toBeNull();

    seo.setPage({ title: 'Page not found', description: 'Missing page', path: '/nope', noindex: true });
    expect(block('breadcrumb')).toBeNull();
  });

  it('keeps page data when the same page sets its meta again (CMS reply)', () => {
    seo.set('Home', 'Home page', '/');
    seo.setJsonLd('organization', { '@type': 'Organization' });
    seo.set('Home from the CMS', 'CMS description', '/');

    expect(jsonLd('organization')['@type']).toBe('Organization');
  });

  it('drops the previous page data on a new path', () => {
    seo.set('Home', 'Home page', '/');
    seo.setJsonLd('organization', { '@type': 'Organization' });
    seo.set('About', 'About us', '/about');

    expect(block('organization')).toBeNull();
    expect(document.head.querySelectorAll('script[data-ws-json-ld]').length).toBe(1);
  });

  it('replaces a block by id and removes it with null', () => {
    seo.setJsonLd('website', { name: 'One' });
    seo.setJsonLd('website', { name: 'Two' });
    expect(document.head.querySelectorAll('script[data-ws-json-ld="website"]').length).toBe(1);
    expect(jsonLd('website').name).toBe('Two');

    seo.setJsonLd('website', null);
    expect(block('website')).toBeNull();
  });

  it('escapes "<" so text cannot close the script element', () => {
    seo.set('Fleet </script><b>', 'x', '/fleet-test');

    expect(block('breadcrumb')?.textContent).not.toContain('<');
    expect(jsonLd('breadcrumb').itemListElement[1].name).toBe('Fleet </script><b>');
  });
});
