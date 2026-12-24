import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { CargoApi } from '../core/cargo-api.service';
import { clock, dayMonth, kg, money, onBoard, packs } from '../core/cargo-format';
import { CargoLoad, LoadBilty } from '../core/cargo.models';
import { BothComponent, PrintBarComponent, printWhenReady, recordForPrint } from './print-ui';

export interface LoadSheet { bilties: LoadBilty[]; packages: number; weight: number; collect: string; }

/** What the driver still has to deliver and collect. Once the load is closed the sheet shows everything that was on it. */
export function loadSheet(l: CargoLoad): LoadSheet {
  const bilties = l.isOpen ? onBoard(l) : l.bilties, due = new Map<string, number>();
  for (const b of bilties) if (b.paymentTerm === 'ToPay' && b.freight > 0) due.set(b.currencyCode, (due.get(b.currencyCode) ?? 0) + b.freight);
  return {
    bilties, packages: bilties.reduce((n, b) => n + b.packageCount, 0), weight: bilties.reduce((n, b) => n + b.weightKg, 0),
    // One company has one currency, but a currency changed in between must not be added to the other one.
    collect: [...due].map(([currency, sum]) => money(sum, currency)).join(' + ') || money(0, bilties[0]?.currencyCode ?? null),
  };
}

/** One A4 page for the driver in English and Urdu: where each bilty goes, who gets it and how much to collect. */
@Component({
  selector: 'cg-print-load',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PrintBarComponent, BothComponent],
  template: `
    <cg-print-bar [title]="load() ? 'Load sheet, ' + load()!.vehiclePlate : 'Load sheet'" [ready]="!!load()" [error]="error()" (print)="print()" />
    @if (load(); as l) {
      <article class="sheet">
        <header>
          <div><div class="company">{{ l.company?.name }}</div>@if (l.company?.phone) { <div>{{ l.company!.phone }}</div> }</div>
          <div class="right"><div class="name"><h1>Load sheet</h1><span lang="ur" dir="rtl">لوڈ شیٹ</span></div><div>{{ date(l.loadedAt) }}, {{ clock(l.loadedAt) }}</div></div>
        </header>
        <div class="grid">
          <div class="line">
            <div><cg-both en="Vehicle" ur="گاڑی نمبر" /><div class="big">{{ l.vehiclePlate }}</div>@if (l.vehicleType) { <div>{{ l.vehicleType }}</div> }</div>
            <div><cg-both en="Driver" ur="ڈرائیور" /><div class="big">{{ l.driverName || '&nbsp;' }}</div>@if (l.driverPhone) { <div>{{ l.driverPhone }}</div> }</div>
          </div>
          <div class="line">
            <div><cg-both en="From" ur="کہاں سے" /><div class="v">{{ l.fromPlace }}</div></div><div><cg-both en="Bilties" ur="بلٹیاں" /><div class="v">{{ s().bilties.length }}</div></div>
            <div><cg-both en="Packages" ur="تعداد" /><div class="v">{{ s().packages.toLocaleString('en-US') }}</div></div><div><cg-both en="Weight" ur="وزن" /><div class="v">{{ kg(s().weight) }}</div></div>
          </div>
        </div>
        <table>
          <thead><tr><th scope="col" style="width:21%"><span lang="ur" dir="rtl">کہاں تک</span>Take to</th><th scope="col" style="width:31%"><span lang="ur" dir="rtl">وصول کرنے والا</span>Give to</th>
            <th scope="col" class="r" style="width:18%"><span lang="ur" dir="rtl">تعداد</span>Packages</th><th scope="col" class="r" style="width:18%"><span lang="ur" dir="rtl">وصول کرنا ہے</span>Collect</th><th scope="col" class="c" style="width:12%"><span lang="ur" dir="rtl">مکمل</span>Done</th></tr></thead>
          <tbody>
            @for (b of s().bilties; track b.id) {
              <tr><td>{{ b.destinationCity }}<div>{{ b.biltyNo }}</div></td><td>{{ b.receiverName }}@if (b.receiverPhone) { <div>{{ b.receiverPhone }}</div> }</td><td class="r">{{ packs(b.packageCount, b.packing) }}<div>{{ kg(b.weightKg) }}</div></td>
                <td class="r">{{ collect(b) }}</td><td class="c"><span class="tick"></span></td></tr>
            }
          </tbody>
        </table>
        <div class="total"><div><b>Total to collect</b><div lang="ur" dir="rtl">کل رقم وصول کرنی ہے</div></div><div class="sum">{{ s().collect }}</div></div>
        <div class="fill"></div>
        <div class="signs"><cg-both en="Loaded by" ur="دستخط" /><cg-both en="Driver" ur="دستخط" /></div>
      </article>
    }`,
  styleUrl: './print-font.scss',
  styles: [`
    /* The margin belongs to the paper here, because a long list runs over more than one page. */
    @page { size: A4 portrait; margin: 14mm 15mm; }
    :host { display: block; min-height: 100vh; background: #E3E9E8; }
    .sheet { width: 210mm; min-height: 297mm; margin: 20px auto; padding: 14mm 15mm; background: #fff; color: #0F1F1D; font: 400 14px/1.4 Inter, system-ui, sans-serif; display: flex; flex-direction: column; gap: 22px; }
    header { display: flex; align-items: flex-start; justify-content: space-between; gap: 24px; } .company { margin-bottom: 6px; font-size: 26px; font-weight: 800; letter-spacing: -0.01em; line-height: 1.2; }
    .right { text-align: right; } .name { display: flex; align-items: center; justify-content: flex-end; gap: 12px; } h1 { margin: 0; font-size: 22px; font-weight: 700; } .name span { font-size: 22px; font-weight: 700; line-height: 1.9; }
    .grid { border: 1px solid #8A9996; border-top: 0; } .line { display: flex; border-top: 1px solid #8A9996; } .line > div { flex: 1; min-width: 0; padding: 4px 14px 10px; overflow-wrap: anywhere; } .line > div + div { border-left: 1px solid #8A9996; }
    .big { font-size: 22px; font-weight: 700; line-height: 1.3; } .v { font-size: 16px; font-weight: 700; line-height: 1.3; }
    table { width: 100%; table-layout: fixed; border-collapse: separate; border-spacing: 0; border: 1px solid #8A9996; } tr { break-inside: avoid; } th { padding: 6px 12px; font-size: 12px; font-weight: 600; text-align: left; color: #4A5A57; vertical-align: bottom; }
    th span { display: block; font-size: 13px; font-weight: 400; line-height: 2; text-align: inherit; } td { padding: 12px 12px 14px; border-top: 1px solid #8A9996; font-size: 15px; font-weight: 600; vertical-align: top; overflow-wrap: anywhere; } td div { margin-top: 2px; font-size: 13px; font-weight: 400; }
    .r { text-align: right; } .c { text-align: center; } .tick { display: inline-block; width: 22px; height: 22px; border: 2px solid #0F1F1D; box-sizing: border-box; }
    .total { border: 2px solid #0F1F1D; display: flex; align-items: center; justify-content: space-between; gap: 20px; padding: 10px 16px 12px; break-inside: avoid; } .total b { font-size: 16px; } .total [lang] { font-size: 14px; line-height: 2; text-align: left; } .sum { font-size: 28px; font-weight: 800; }
    .fill { flex: 1; } .signs { display: flex; gap: 28px; margin-top: 60px; break-inside: avoid; } .signs > * { flex: 1; border-top: 1px solid #0F1F1D; padding-top: 4px; }
    @media print { :host { min-height: 0; background: #fff; } thead { display: table-header-group; } .sheet { width: calc(100% - 1px); min-height: 267mm; margin: 0; padding: 0; } }
  `],
})
export class PrintLoadPage {
  private readonly api = inject(CargoApi);
  private readonly src = recordForPrint((id) => this.api.load(id), (l) => `Load sheet ${l.vehiclePlate}`, 'load');
  readonly load = this.src.record; readonly error = this.src.error;
  readonly s = computed(() => loadSheet(this.load()!));
  readonly packs = packs; readonly kg = kg; readonly clock = clock; readonly print = printWhenReady;
  readonly date = (iso: string) => dayMonth(iso, new Date(), true);
  collect(b: LoadBilty): string { return b.paymentTerm === 'ToPay' ? money(b.freight, b.currencyCode) : b.paymentTerm === 'Paid' ? 'Paid' : 'On account'; }
}
