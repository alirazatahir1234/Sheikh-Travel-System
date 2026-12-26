import { ChangeDetectionStrategy, Component } from '@angular/core';
import { dayMonth, kg, money, packs } from '../core/cargo-format';
import { BiltyDetail, FreightTerm } from '../core/cargo.models';
import { BothComponent, CargoQrComponent, PrintBarComponent, biltyForPrint, printWhenReady } from './print-ui';
import { scanUrl } from './qr';

const COPIES = ['Sender copy', 'Driver copy', 'Receiver copy'];
const PAID_BY: Record<FreightTerm, { en: string; line: string; ur: string }> = {
  ToPay: { en: 'To pay', line: 'Receiver pays on delivery', ur: 'وصول کرنے والا ادا کرے گا' },
  Paid: { en: 'Paid', line: 'Sender has paid', ur: 'بھیجنے والے نے ادا کر دیا' },
  OnAccount: { en: 'On account', line: "Goes on the sender's account", ur: 'بھیجنے والے کے کھاتے میں' },
};

/** The bilty on A4 in English and Urdu, three copies. A browser page, because PDF libraries do not join Urdu letters. */
@Component({
  selector: 'cg-print-bilty',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PrintBarComponent, CargoQrComponent, BothComponent],
  template: `
    <cg-print-bar [title]="bilty() ? 'Bilty ' + bilty()!.biltyNo + ', 3 copies' : 'Bilty'" [ready]="!!bilty()" [error]="error()" (print)="print()" />
    @if (bilty(); as b) {
      @for (copy of copies; track copy) {
        <article class="sheet">
          <header>
            <div><div class="company">{{ b.company.name }}</div>
              @if (b.company.address) { <div>{{ b.company.address }}</div> }
              @if (contact(b)) { <div>{{ contact(b) }}</div> }</div>
            <div class="right">
              <div class="no"><div class="name"><h1>Bilty</h1><span lang="ur" dir="rtl">بلٹی</span></div><div class="number">{{ b.biltyNo }}</div><div>{{ date(b.createdAt) }}</div></div>
              <cg-qr [text]="url(b)" [label]="'QR code for ' + b.biltyNo" [px]="124" />
            </div>
          </header>
          @if (b.status === 'Cancelled') { <div class="cancelled">CANCELLED</div> }
          <div class="grid">
            <div class="line"><div><cg-both en="From" ur="کہاں سے" /><div class="big">{{ b.originCity }}</div></div><div><cg-both en="To" ur="کہاں تک" /><div class="big">{{ b.destinationCity }}</div></div></div>
            <div class="line">
              <div><cg-both en="Sender" ur="بھیجنے والا" /><div class="v">{{ b.senderName }}</div>@for (x of [b.originAddress, b.senderPhone, b.senderNtn ? 'NTN ' + b.senderNtn : null]; track $index) { @if (x) { <div>{{ x }}</div> } }</div>
              <div><cg-both en="Receiver" ur="وصول کرنے والا" /><div class="v">{{ b.receiverName }}</div>@for (x of [b.destinationAddress, b.receiverPhone, b.receiverNtn ? 'NTN ' + b.receiverNtn : null]; track $index) { @if (x) { <div>{{ x }}</div> } }</div>
            </div>
            <div class="line">
              <div><cg-both en="Vehicle" ur="گاڑی نمبر" /><div class="v">{{ ride(b).plate || '&nbsp;' }}</div>@if (b.vehicle?.vehicleType) { <div>{{ b.vehicle!.vehicleType }}</div> }</div>
              <div><cg-both en="Driver" ur="ڈرائیور" /><div class="v">{{ ride(b).driver || '&nbsp;' }}</div>@if (b.vehicle?.driverPhone) { <div>{{ b.vehicle!.driverPhone }}</div> }</div>
              <div><cg-both en="Reason" ur="بھیجنے کی وجہ" /><div class="v">{{ b.reason || '&nbsp;' }}</div></div>
            </div>
          </div>
          <table>
            <thead><tr><th scope="col" style="width:40%"><span lang="ur" dir="rtl">مال کی تفصیل</span>Goods</th><th scope="col" class="r"><span lang="ur" dir="rtl">تعداد</span>Packages</th>
              <th scope="col" class="r"><span lang="ur" dir="rtl">وزن</span>Weight</th><th scope="col" class="r"><span lang="ur" dir="rtl">مالیت</span>Value</th></tr></thead>
            <tbody><tr><td>{{ b.goods }}<div class="labels">{{ labels(b) }}</div></td><td class="r">{{ packs(b.packageCount, b.packing) }}</td><td class="r">{{ kg(b.weightKg) }}</td>
              <td class="r">{{ b.goodsValue != null ? money(b.goodsValue, b.currencyCode) : '' }}</td></tr></tbody>
          </table>
          <div class="freight">
            <div><div class="name"><b>Freight</b><span lang="ur" dir="rtl">کرایہ</span></div><div class="amount">{{ money(b.freight, b.currencyCode) }}</div></div>
            <div class="r"><div class="term">{{ paidBy[b.paymentTerm].en }}</div><div>{{ paidBy[b.paymentTerm].line }}</div><div lang="ur" dir="rtl" class="ur-line">{{ paidBy[b.paymentTerm].ur }}</div></div>
          </div>
          <div class="fill"></div>
          <div class="signs"><cg-both en="Sender" ur="دستخط" /><cg-both en="Driver" ur="دستخط" /><cg-both en="Receiver" ur="دستخط" /></div>
          <footer><span>{{ copy }}</span><span>Scan the code to open this bilty</span></footer>
        </article>
      }
    }`,
  styleUrl: './print-font.scss',
  styles: [`
    @page { size: A4 portrait; margin: 0; }
    :host { display: block; min-height: 100vh; background: #E3E9E8; }
    .sheet { width: 210mm; height: 297mm; margin: 20px auto; padding: 14mm 15mm; background: #fff; color: #0F1F1D; font: 400 14px/1.4 Inter, system-ui, sans-serif; display: flex; flex-direction: column; gap: 20px; overflow: hidden; }
    header { display: flex; align-items: flex-start; justify-content: space-between; gap: 24px; }
    .company { margin-bottom: 6px; font-size: 26px; font-weight: 800; letter-spacing: -0.01em; line-height: 1.2; }
    .right { display: flex; align-items: flex-start; gap: 10px; } .no { text-align: right; } .name { display: flex; align-items: center; gap: 12px; } .no .name { justify-content: flex-end; }
    h1 { margin: 0; font-size: 20px; font-weight: 700; } .no .name span { font-size: 24px; font-weight: 700; line-height: 1.9; } .number { margin-bottom: 6px; font-size: 30px; font-weight: 800; letter-spacing: -0.01em; line-height: 1.1; white-space: nowrap; }
    .cancelled { padding: 8px; border: 3px solid #991B1B; color: #991B1B; font-size: 22px; font-weight: 800; text-align: center; letter-spacing: .1em; }
    .grid { border: 1px solid #8A9996; border-top: 0; } .line { display: flex; border-top: 1px solid #8A9996; } .line > div { flex: 1; min-width: 0; padding: 4px 14px 10px; overflow-wrap: anywhere; } .line > div + div { border-left: 1px solid #8A9996; }
    .big { font-size: 24px; font-weight: 700; line-height: 1.3; } .v { font-size: 16px; font-weight: 700; line-height: 1.3; }
    table { width: 100%; border-collapse: separate; border-spacing: 0; border: 1px solid #8A9996; } th { padding: 2px 14px 6px; border-bottom: 1px solid #8A9996; font-size: 12px; font-weight: 600; text-align: left; color: #4A5A57; vertical-align: bottom; }
    th span { display: block; font-size: 13px; font-weight: 400; line-height: 2; } td { padding: 12px 14px 18px; font-size: 16px; font-weight: 600; vertical-align: top; overflow-wrap: anywhere; } .labels { font-size: 14px; font-weight: 400; } .r { text-align: right !important; }
    .freight { border: 2px solid #0F1F1D; display: flex; align-items: center; justify-content: space-between; gap: 20px; padding: 8px 16px 10px; } .freight .name span { font-size: 15px; line-height: 2; }
    .amount { font-size: 28px; font-weight: 800; line-height: 1.15; } .term { font-size: 20px; font-weight: 800; } .ur-line { text-align: right; line-height: 2; }
    .fill { flex: 1; } .signs { display: flex; gap: 28px; } .signs > * { flex: 1; border-top: 1px solid #0F1F1D; padding-top: 4px; }
    footer { display: flex; justify-content: space-between; gap: 16px; font-size: 12px; color: #4A5A57; }
    @media print { :host { background: #fff; } .sheet { margin: 0; break-after: page; } .sheet:last-of-type { break-after: auto; } }
  `],
})
export class PrintBiltyPage {
  private readonly src = biltyForPrint((b) => `Bilty ${b.biltyNo}`);
  readonly bilty = this.src.bilty; readonly error = this.src.error;
  readonly copies = COPIES; readonly paidBy = PAID_BY; readonly packs = packs; readonly kg = kg; readonly money = money; readonly print = printWhenReady;
  readonly url = (b: BiltyDetail) => scanUrl(b.publicCode);
  readonly date = (iso: string) => dayMonth(iso, new Date(), true);

  contact(b: BiltyDetail): string { return [b.company.phone, b.company.taxNumber ? `NTN ${b.company.taxNumber}` : null].filter(Boolean).join(', '); }
  /** The vehicle it is on, or the last one it was on; empty lines are filled by hand before loading. */
  ride(b: BiltyDetail): { plate: string; driver: string } {
    const last = b.movements.at(-1);
    return { plate: b.vehicle?.vehiclePlate ?? last?.vehiclePlate ?? '', driver: b.vehicle?.driverName ?? last?.driverName ?? '' };
  }
  labels(b: BiltyDetail): string {
    const no = (n: number) => `${b.biltyNo}-${String(n).padStart(3, '0')}`;
    return b.packageCount === 1 ? `Label ${no(1)}` : `Labels ${no(1)} to ${no(b.packageCount)}`;
  }
}
