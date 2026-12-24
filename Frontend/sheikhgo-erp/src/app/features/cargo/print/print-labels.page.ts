import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { dayMonth } from '../core/cargo-format';
import { BiltyDetail } from '../core/cargo.models';
import { CargoQrComponent, PrintBarComponent, biltyForPrint, printWhenReady } from './print-ui';
import { scanUrl } from './qr';

/** More labels than this at once make the browser's print window very slow. */
const MAX_AT_ONCE = 300;

/** The first and last label to print, kept inside the bilty and inside one print run. */
export function labelRange(from: number, to: number, count: number): { from: number; to: number } {
  const a = Math.min(Math.max(1, Math.floor(from) || 1), count), b = Math.min(Math.max(a, Math.floor(to) || count), count);
  return { from: a, to: Math.min(b, a + MAX_AT_ONCE - 1) };
}

/** One 4 by 6 inch label for each package. */
@Component({
  selector: 'cg-print-labels',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PrintBarComponent, CargoQrComponent],
  template: `
    <cg-print-bar [title]="bilty() ? 'Labels for ' + bilty()!.biltyNo : 'Labels'" [ready]="!!bilty()" [error]="error()" (print)="print()">
      @if (bilty(); as b) {
        @if (b.packageCount > 1) {
          <label>From <input type="number" min="1" [max]="b.packageCount" [value]="range().from" (change)="from.set(+$any($event.target).value)" /></label>
          <label>to <input type="number" min="1" [max]="b.packageCount" [value]="range().to" (change)="to.set(+$any($event.target).value)" /></label>
          <span>of {{ b.packageCount }}</span>
        }
      }
    </cg-print-bar>
    @if (bilty(); as b) {
      @for (n of numbers(); track n) {
        <article class="label">
          <div class="top"><span>{{ b.company.name }}</span><span>{{ date(b.createdAt) }}</span></div>
          <div class="to"><div>To</div><h1 [class.long]="b.destinationCity.length > 9">{{ b.destinationCity }}</h1><div class="who">{{ b.receiverName }}</div>@if (b.destinationAddress) { <div>{{ b.destinationAddress }}</div> }</div>
          <div>From {{ b.senderName }}, {{ b.originCity }}</div>
          <div class="fill"></div>
          <div class="foot"><div><div>Package</div><div class="n" [class.long]="b.packageCount > 99">{{ n }} of {{ b.packageCount }}</div><div class="no">{{ no(b, n) }}</div></div><cg-qr [text]="url(b, n)" [label]="'QR code for ' + no(b, n)" [px]="150" /></div>
        </article>
      }
    }`,
  styles: [`
    @page { size: 4in 6in; margin: 0; }
    :host { display: block; min-height: 100vh; background: #E3E9E8; }
    input { width: 76px; height: 40px; padding: 0 8px; border: 1px solid #D5DFDD; border-radius: 8px; font: inherit; }
    .label { width: 4in; height: 6in; margin: 16px auto; padding: .3in .28in .24in; background: #fff; color: #000; font: 400 16px/1.35 Inter, system-ui, sans-serif; display: flex; flex-direction: column; gap: 14px; overflow: hidden; }
    .top { display: flex; justify-content: space-between; align-items: baseline; gap: 12px; font-weight: 600; } .top span:last-child { white-space: nowrap; }
    .to { border-top: 3px solid #000; padding-top: 12px; overflow-wrap: anywhere; } h1 { margin: 0; font-size: 58px; font-weight: 800; letter-spacing: -0.03em; line-height: 1.05; } h1.long { font-size: 38px; }
    .who { margin-top: 6px; font-size: 18px; font-weight: 700; } .fill { flex: 1; }
    .foot { border-top: 3px solid #000; padding-top: 12px; display: flex; justify-content: space-between; align-items: flex-end; gap: 8px; } .n { font-size: 40px; font-weight: 800; letter-spacing: -0.02em; line-height: 1.05; white-space: nowrap; } .n.long { font-size: 24px; }
    .no { margin-top: 10px; font-weight: 700; white-space: nowrap; }
    @media print { :host { background: #fff; } .label { margin: 0; break-after: page; } .label:last-of-type { break-after: auto; } }
  `],
})
export class PrintLabelsPage {
  private readonly src = biltyForPrint((b) => `Labels ${b.biltyNo}`);
  readonly bilty = this.src.bilty; readonly error = this.src.error; readonly print = printWhenReady;
  readonly from = signal(1);
  readonly to = signal(0);
  readonly range = computed(() => labelRange(this.from(), this.to(), this.bilty()?.packageCount ?? 1));
  readonly numbers = computed(() => { const r = this.range(); return Array.from({ length: r.to - r.from + 1 }, (_, i) => r.from + i); });
  readonly date = (iso: string) => dayMonth(iso, new Date(), true);
  readonly url = (b: BiltyDetail, n: number) => scanUrl(b.publicCode, n);
  readonly no = (b: BiltyDetail, n: number) => `${b.biltyNo}-${String(n).padStart(3, '0')}`;
}
