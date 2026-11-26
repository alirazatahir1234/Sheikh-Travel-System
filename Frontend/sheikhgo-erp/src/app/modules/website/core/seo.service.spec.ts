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
