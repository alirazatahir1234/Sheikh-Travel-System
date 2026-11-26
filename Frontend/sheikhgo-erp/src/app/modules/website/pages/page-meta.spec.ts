import { Type } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Meta, Title } from '@angular/platform-browser';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { AboutPage } from './about/about.page';
import { AiSolutionsPage } from './ai-solutions/ai-solutions.page';
import { FeaturesPage } from './features/features.page';

/**
 * Code defaults for search snippets. Search results cut titles near 60 characters and
 * descriptions near 155; under about 120 the snippet wastes space. (Website admin CMS values
 * replace these defaults when set.)
 */
describe('Marketing page titles and descriptions', () => {
  const pages: [string, Type<unknown>][] = [
    ['/features', FeaturesPage],
    ['/about', AboutPage],
    ['/ai-solutions', AiSolutionsPage],
  ];

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), provideNoopAnimations()],
    });
  });

  for (const [path, page] of pages) {
    it(`${path} has a specific title and a 120–155 character description`, () => {
      TestBed.createComponent(page).detectChanges();

      const title = TestBed.inject(Title).getTitle();
      const description = TestBed.inject(Meta).getTag('name="description"')?.content ?? '';

      expect(title.length).withContext(title).toBeLessThanOrEqual(60);
      expect(title.split('|')[0].trim().split(' ').length).withContext(title).toBeGreaterThan(1);
      expect(description.length).withContext(description).toBeGreaterThanOrEqual(120);
      expect(description.length).withContext(description).toBeLessThanOrEqual(155);
    });
  }
});
