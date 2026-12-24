import { ChangeDetectionStrategy, Component, Signal, ViewEncapsulation, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { Title } from '@angular/platform-browser';
import { Observable, catchError, filter, map, of, switchMap } from 'rxjs';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { routeParam } from '../../fleet-v2/core/route-signals';
import { CargoApi } from '../core/cargo-api.service';
import { BiltyDetail } from '../core/cargo.models';
import { qrPath } from './qr';

@Component({
  selector: 'cg-qr',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<svg [attr.width]="px()" [attr.height]="px()" [attr.viewBox]="'0 0 ' + q().size + ' ' + q().size" role="img" [attr.aria-label]="label()" shape-rendering="crispEdges">
    <path [attr.d]="'M0 0h' + q().size + 'v' + q().size + 'H0z'" fill="#fff" /><path [attr.d]="q().path" fill="#000" /></svg>`,
  styles: [':host { display: block; flex-shrink: 0; } svg { display: block; }'],
})
export class CargoQrComponent {
  text = input.required<string>();
  label = input('QR code');
  px = input(120);
  q = computed(() => qrPath(this.text()));
}

/** English and Urdu name of one field, as on a paper bilty. */
@Component({
  selector: 'cg-both',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span>{{ en() }}</span><span lang="ur" dir="rtl">{{ ur() }}</span>`,
  styles: [`:host { display: flex; justify-content: space-between; align-items: center; gap: 8px; font-size: 12px; font-weight: 600; line-height: 1.3; color: #4A5A57; }
    [lang='ur'] { font-family: 'Noto Nastaliq Urdu', 'Geeza Pro', serif; font-size: 13px; font-weight: 400; line-height: 2; }`],
})
export class BothComponent { en = input.required<string>(); ur = input.required<string>(); }

/** The bar over a print page. It is not printed, and it lets the document run over as many sheets as it needs. */
@Component({
  selector: 'cg-print-bar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // Not scoped, because the rules for html, body and the loading screen are outside this component.
  encapsulation: ViewEncapsulation.None,
  template: `<div class="bar"><b>{{ title() }}</b><ng-content /><span class="gap"></span><button type="button" [disabled]="!ready()" (click)="print.emit()">Print</button></div>
    @if (error(); as e) { <p role="alert">{{ e }}</p> } @else if (!ready()) { <p role="status">Preparing the page…</p> }`,
  styles: [`
    cg-print-bar .bar { position: sticky; top: 0; z-index: 1; display: flex; flex-wrap: wrap; align-items: center; gap: 12px; padding: 12px 20px; background: #fff; border-bottom: 1px solid #E3E9E8; font: 500 14px Inter, system-ui, sans-serif; color: #0F1F1D; }
    cg-print-bar .gap { flex: 1; } cg-print-bar button { min-height: 44px; padding: 0 24px; border: 0; border-radius: 9px; background: #0B7A70; color: #fff; font: inherit; font-weight: 700; cursor: pointer; } cg-print-bar button:disabled { opacity: .5; cursor: default; }
    cg-print-bar p { margin: 0; padding: 48px 20px; text-align: center; font: 500 15px Inter, system-ui, sans-serif; color: #33433F; }
    @media print {
      cg-print-bar, app-splash, .cdk-overlay-container { display: none !important; }
      html, body { height: auto !important; min-height: 0 !important; margin: 0 !important; overflow: visible !important; background: #fff !important; }
    }
  `],
})
export class PrintBarComponent {
  title = input.required<string>();
  ready = input(false);
  error = input<string | null>(null);
  print = output<void>();
}

export interface PrintBilty { bilty: Signal<BiltyDetail | null>; error: Signal<string | null>; }

/** The bilty of the address (:id), for a print page. Call it in a field initializer. */
export function biltyForPrint(fileName: (b: BiltyDetail) => string): PrintBilty {
  const api = inject(CargoApi), src = recordForPrint((id) => api.bilty(id), fileName, 'bilty');
  return { bilty: src.record, error: src.error };
}

/** What a print page shows: the record of the address (:id), and why it could not be read. Call it in a field initializer. */
export function recordForPrint<T>(read: (id: number) => Observable<T>, fileName: (r: T) => string, what: string): { record: Signal<T | null>; error: Signal<string | null> } {
  const title = inject(Title), record = signal<T | null>(null), error = signal<string | null>(null);
  toObservable(routeParam('id')).pipe(
    map(Number), filter((id) => id > 0),
    switchMap((id) => read(id).pipe(catchError((e: unknown) => {
      error.set(e instanceof HttpErrorResponse && e.status === 404 ? `This ${what} was not found in the selected company.` : apiErrorMessage(e, `The ${what} could not be loaded.`));
      return of(null);
    }))),
    takeUntilDestroyed(),
  ).subscribe((r) => { record.set(r); if (r) title.setTitle(fileName(r)); });
  return { record, error };
}

/** Prints once the Urdu font is there; otherwise the first copy would come out in a fallback font. */
export async function printWhenReady(): Promise<void> {
  try { await document.fonts.ready; } catch { /* print with what there is */ }
  window.print();
}
