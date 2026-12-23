import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { PlanVersion, PlanVersionDraft, PlanVersionEditor } from '../../../core/subscription/subscription.models';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { PlanEditorPage } from './plan-editor.page';

const BASE = {
  planCode: 'STARTER', planName: 'Starter', pricingModel: 'PerUnit', currencyCode: 'PKR', unitPriceMonthly: 1500,
  priceYearly: 16000, quarterlyDiscountPct: 0, yearlyDiscountPct: 0, offerMonthly: true, offerQuarterly: false, offerYearly: true,
  minUnits: 1, setupFee: 0, trialDays: 0, invoiceLeadDays: 7, paymentTermsDays: 7, graceDays: 7, restrictDays: 7,
  suspendedIngestDays: 30, retentionDays: 90, reminderDays: [], planGroup: 'standard', allowSelfUpgrade: false,
  allowSelfDowngrade: false, limits: [], tenantCount: 0
};

/** Draft v4 of Starter. ACCESS is off in it (an old plan); v3 had Rental as an add-on and Routes off. */
const DRAFT = {
  ...BASE, id: 9, version: 4, status: 'Draft',
  modules: ['DASHBOARD', 'GPS', 'FLEET', 'ALERTS'], addOnModules: []
} as unknown as PlanVersion;
const PUBLISHED = {
  ...BASE, id: 7, version: 3, status: 'Published',
  modules: ['DASHBOARD', 'GPS', 'ACCESS', 'FLEET', 'ALERTS'], addOnModules: ['RENTAL']
} as unknown as PlanVersion;

const EDITOR: PlanVersionEditor = {
  version: DRAFT,
  publish: { draftVersion: 4, publishedVersion: 3, changes: ['Removed: Access', 'Price per month 1,500 → 1,600'], tenantsOnPublished: 0, tenantNames: [] },
  moduleOptions: [
    { code: 'DASHBOARD', name: 'Dashboard', group: 'Core' },
    { code: 'GPS', name: 'Fleet Tracking', group: 'Core' },
    { code: 'ACCESS', name: 'Access', group: 'Core' },
    { code: 'FLEET', name: 'Fleet', group: 'Fleet' },
    { code: 'RENTAL', name: 'Rental', group: 'Fleet' },
    { code: 'TRAVEL', name: 'Routes', group: 'Travel' },
    { code: 'ALERTS', name: 'Fleet Alerts', group: 'Alerts' }
  ],
  allVersions: [4, 3]
} as unknown as PlanVersionEditor;

describe('PlanEditorPage — modules & features card', () => {
  let fixture: ComponentFixture<PlanEditorPage>;
  let page: PlanEditorPage;
  let saved: PlanVersionDraft | null;

  beforeEach(() => {
    saved = null;
    TestBed.configureTestingModule({
      imports: [PlanEditorPage],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: UiToastService, useValue: { success: () => undefined } },
        {
          provide: SubscriptionApiService,
          useValue: {
            getPlanVersion: () => of(EDITOR),
            getCatalog: () => of({ plans: [{ planCode: 'STARTER', current: PUBLISHED }] }),
            saveDraft: (_id: number, draft: PlanVersionDraft) => { saved = draft; return of(9); }
          }
        }
      ]
    });
    fixture = TestBed.createComponent(PlanEditorPage);
    page = fixture.componentInstance;
    fixture.detectChanges();
  });

  const el = (): HTMLElement => fixture.nativeElement as HTMLElement;
  const row = (name: string): HTMLElement => {
    const found = Array.from(el().querySelectorAll<HTMLElement>('.modrow')).find(r => r.querySelector('.mod-name')?.textContent?.trim() === name);
    if (!found) throw new Error(`no module row ${name}`);
    return found;
  };
  const press = (name: string, label: string): void => {
    const button = Array.from(row(name).querySelectorAll<HTMLButtonElement>('.seg button')).find(b => b.textContent?.trim() === label);
    if (!button) throw new Error(`no ${label} button on ${name}`);
    button.click();
    fixture.detectChanges();
  };

  it('locks the Core group as Always included, even a core module the draft had off', () => {
    expect(row('Access').textContent).toContain('Always included');
    expect(row('Access').querySelector('.seg')).toBeNull();
    expect(page.moduleState['ACCESS']).toBe('Included');
  });

  it('shows a three-way switch with a description and counts that follow each click', () => {
    expect(row('Fleet').querySelector('.mod-desc')?.textContent).toContain('Vehicles, drivers');
    expect(page.moduleCounts()).toEqual({ Included: 5, AddOn: 0, None: 2 });
    press('Rental', 'Add-on');
    expect(page.moduleCounts()).toEqual({ Included: 5, AddOn: 1, None: 1 });
    expect(row('Rental').querySelector('.seg button.on')?.textContent?.trim()).toBe('Add-on');
    expect(page.dirty()).toBeTrue();
    const c = page.moduleCounts();
    expect(c.Included + c.AddOn + c.None).toBe(EDITOR.moduleOptions.length);
  });

  it('filters by state and by search text', () => {
    page.moduleFilter.set('None');
    fixture.detectChanges();
    expect(Array.from(el().querySelectorAll('.mod-name')).map(n => n.textContent?.trim())).toEqual(['Rental', 'Routes']);
    page.moduleFilter.set('All');
    page.moduleQuery.set('zzz');
    fixture.detectChanges();
    expect(el().querySelector('.mod-empty')?.textContent).toContain('No modules match');
  });

  it('switches a whole group with Include all and Turn all off', () => {
    page.setGroup('Fleet', 'Included');
    expect(page.moduleState['RENTAL']).toBe('Included');
    page.setGroup('Fleet', 'None');
    expect(page.moduleState['FLEET']).toBe('None');
    page.setGroup('Core', 'None');
    expect(page.moduleState['DASHBOARD']).toBe('Included');
  });

  it('lists module changes against the published version live, and drops the server module lines', () => {
    expect(page.moduleChanges()).toEqual([{ name: 'Rental', from: 'Add-on', to: 'Off' }]);
    press('Routes', 'Included');
    expect(page.moduleChanges()).toContain({ name: 'Routes', from: 'Off', to: 'Included' });
    expect(el().querySelector('.mod-changes')?.textContent).toContain('Routes');
    expect(page.otherChanges()).toEqual(['Price per month 1,500 → 1,600']);
  });

  it('saves core modules as Included', () => {
    page.save();
    expect(saved?.modules).toContain('ACCESS');
    expect(saved?.modules).toContain('DASHBOARD');
  });
});
