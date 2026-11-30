import { Component, Injectable, inject, signal } from '@angular/core';

export interface Toast { id: number; kind: 'ok' | 'error' | 'info'; text: string; }

@Injectable({ providedIn: 'root' })
export class ToastService {
  readonly items = signal<Toast[]>([]);
  private seq = 0;

  show(text: string, kind: Toast['kind'] = 'ok', ms = 4500): void {
    const id = ++this.seq;
    this.items.update((l) => [...l, { id, kind, text }]);
    setTimeout(() => this.dismiss(id), ms);
  }
  error(text: string): void { this.show(text, 'error', 7000); }
  dismiss(id: number): void { this.items.update((l) => l.filter((t) => t.id !== id)); }
}

@Component({
  selector: 'sg-toasts',
  template: `
    <div class="host" aria-live="polite">
      @for (t of toast.items(); track t.id) {
        <div class="t" [class]="t.kind" role="status">
          <span>{{ t.text }}</span>
          <button type="button" aria-label="Dismiss" (click)="toast.dismiss(t.id)">×</button>
        </div>
      }
    </div>`,
  styles: [`
    .host { position: fixed; right: 20px; bottom: 20px; z-index: 2000; display: flex; flex-direction: column; gap: 8px; max-width: min(420px, calc(100vw - 40px)); }
    .t { display: flex; gap: 12px; align-items: flex-start; padding: 12px 14px; border-radius: 12px; background: #0E3D3A; color: #fff; font-size: 13px; font-weight: 600; box-shadow: var(--shadow-pop); }
    .t.error { background: #991B1B; }
    .t.info { background: #1D4ED8; }
    .t span { flex: 1; line-height: 1.4; }
    button { background: transparent; border: 0; color: #fff; font-size: 18px; line-height: 1; cursor: pointer; padding: 0 2px; }
  `]
})
export class ToastHostComponent { toast = inject(ToastService); }
