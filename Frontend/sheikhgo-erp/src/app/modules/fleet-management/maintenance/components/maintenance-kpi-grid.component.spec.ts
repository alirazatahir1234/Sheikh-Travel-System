import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MaintenanceKpis } from '../../../../core/models/maintenance.model';
import { MaintenanceKpiGridComponent } from './maintenance-kpi-grid.component';

const KPIS: MaintenanceKpis = {
  totalVehicles: 128,
  dueForService: 12,
  underMaintenance: 4,
  overdueServices: 3,
  monthlyMaintenanceCost: 1_250_000,
  activeWorkOrders: 9,
  pendingRequests: 2,
};

const LABELS = ['Total Vehicles', 'Due for Service', 'Under Maintenance', 'Overdue Services', 'Active Work Orders', 'Monthly Cost'];

/**
 * Width the grid gets inside the ERP, by window size and sidebar state. The grid follows this width,
 * not the window's, so the checks hold whatever size the test browser window is.
 */
const WIDTHS: { name: string; width: number; columns: number }[] = [
  { name: '1920 window (page max width)', width: 1392, columns: 6 },
  { name: '1440 window, sidebar collapsed', width: 1324, columns: 6 },
  { name: '1366 window, sidebar open (where QA saw "TOTAL V...")', width: 1070, columns: 3 },
  { name: '1280 window, sidebar open', width: 984, columns: 3 },
  { name: '1024 window, sidebar open', width: 728, columns: 3 },
  { name: '768 tablet', width: 676, columns: 3 },
  { name: 'small tablet / large phone', width: 500, columns: 2 },
  { name: '390 phone', width: 366, columns: 1 },
];

describe('MaintenanceKpiGridComponent (labels are never cut off: QA R3-UX-03, R4-UX-01, ADM-002)', () => {
  let fixture: ComponentFixture<MaintenanceKpiGridComponent>;
  let host: HTMLElement;

  function render(width: number): void {
    fixture = TestBed.createComponent(MaintenanceKpiGridComponent);
    fixture.componentRef.setInput('kpis', KPIS);
    host = fixture.nativeElement as HTMLElement;
    host.style.width = `${width}px`;
    fixture.detectChanges();
  }

  const columnCount = (): number =>
    getComputedStyle(host.querySelector('.kpi-grid') as HTMLElement).gridTemplateColumns.split(' ').length;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [MaintenanceKpiGridComponent] });
  });

  afterEach(() => fixture?.destroy());

  it('shows all six cards with their full labels', () => {
    render(1392);

    const labels = Array.from(host.querySelectorAll('.kpi-label')).map((l) => (l.textContent ?? '').trim());
    expect(labels).toEqual(LABELS);
  });

  for (const { name, width, columns } of WIDTHS) {
    it(`lays out ${columns} column(s) at ${width}px (${name}) with every label fully visible`, () => {
      render(width);

      expect(columnCount()).toBe(columns);

      for (const label of Array.from(host.querySelectorAll<HTMLElement>('.kpi-label'))) {
        const text = (label.textContent ?? '').trim();
        const style = getComputedStyle(label);
        // Not clipped: nothing hidden sideways or below, and no ellipsis rule waiting to cut it.
        expect(style.textOverflow).withContext(text).not.toBe('ellipsis');
        expect(label.scrollWidth).withContext(`${text} width`).toBeLessThanOrEqual(label.clientWidth + 1);
        expect(label.scrollHeight).withContext(`${text} height`).toBeLessThanOrEqual(label.clientHeight + 1);
        // Wraps between words: two lines at most, and still inside its card.
        const twoLines = 2 * parseFloat(style.lineHeight) + 1;
        expect(label.getBoundingClientRect().height).withContext(`${text} lines`).toBeLessThanOrEqual(twoLines);
        const card = (label.closest('.kpi-card') as HTMLElement).getBoundingClientRect();
        expect(label.getBoundingClientRect().right).withContext(`${text} inside card`).toBeLessThanOrEqual(card.right);
      }
    });
  }

  it('keeps the figures of one row on the same line when one label takes two lines', () => {
    render(1290); // six narrow columns: the longest labels wrap

    const labels = Array.from(host.querySelectorAll<HTMLElement>('.kpi-label'));
    const oneLine = parseFloat(getComputedStyle(labels[0]).lineHeight) + 1;
    const wrapped = labels.filter((label) => label.getBoundingClientRect().height > oneLine);
    expect(wrapped.length).withContext('labels on two lines').toBeGreaterThan(0);
    expect(wrapped.length).withContext('labels on two lines').toBeLessThan(labels.length);

    const bottoms = Array.from(host.querySelectorAll<HTMLElement>('.kpi-value'))
      .map((value) => Math.round(value.getBoundingClientRect().bottom));
    expect(new Set(bottoms).size).toBe(1);
  });
});
