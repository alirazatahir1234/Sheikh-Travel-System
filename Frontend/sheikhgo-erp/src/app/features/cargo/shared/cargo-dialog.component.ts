import { AfterViewInit, ChangeDetectionStrategy, Component, ElementRef, OnDestroy, input, output, viewChild } from '@angular/core';
import { IconComponent } from '../../fleet-v2/shared/icon.component';

/** One question over the page. A native modal dialog, so the keyboard stays inside it. A click beside it does not close it: typed text would be lost. */
@Component({
  selector: 'cg-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [IconComponent],
  template: `
    <dialog #box [attr.aria-label]="title()" (cancel)="escape($event)" (close)="shut()">
      <form (submit)="submit($event)" novalidate>
        <div class="head">
          <div><h2>{{ title() }}</h2>@if (sub()) { <p>{{ sub() }}</p> }</div>
          <button type="button" class="x" aria-label="Close" [disabled]="busy()" (click)="closed.emit()"><sg-icon name="close" [size]="20" /></button>
        </div>
        <ng-content />
        @if (error(); as e) { <p class="error" role="alert">{{ e }}</p> }
        <div class="foot">
          <button type="button" class="btn" [disabled]="busy()" (click)="closed.emit()">{{ back() }}</button>
          <button type="submit" class="btn primary go" [class.danger]="danger()" [disabled]="blocked() || busy()">{{ busy() ? 'Saving…' : go() }}</button>
        </div>
      </form>
    </dialog>`,
  styles: [`
    dialog { width: min(560px, calc(100vw - 32px)); max-height: calc(100dvh - 32px); padding: 0; border: 0; border-radius: 16px; background: var(--sg-surface); color: var(--sg-ink); box-shadow: 0 18px 48px rgba(7, 26, 43, .35); overflow-y: auto; }
    dialog::backdrop { background: rgba(7, 26, 43, .55); }
    form { padding: 24px 28px 28px; display: flex; flex-direction: column; gap: 22px; }
    .head { display: flex; align-items: flex-start; justify-content: space-between; gap: 12px; } .head > div { min-width: 0; padding-top: 6px; }
    h2 { margin: 0; font-size: 24px; font-weight: 700; letter-spacing: -0.01em; line-height: 1.25; text-wrap: balance; overflow-wrap: anywhere; } .head p { margin: 6px 0 0; font-size: 15px; color: var(--sg-muted); }
    .x { width: 44px; height: 44px; margin-right: -10px; flex-shrink: 0; border: 0; border-radius: 9px; background: transparent; color: var(--sg-muted); display: flex; align-items: center; justify-content: center; cursor: pointer; } .x:hover { background: var(--sg-surface-2); }
    .error { margin: 0; padding: 12px; border-radius: 10px; background: #FEF2F2; border: 1px solid var(--bad-line); color: var(--bad-fg); font-weight: 600; }
    .foot { display: flex; flex-wrap: wrap-reverse; gap: 10px; } .foot .btn { flex: 1 1 120px; height: 50px; font-size: 15px; } .foot .go { flex: 1 1 200px; }
    .go:disabled { background: var(--sg-line-2); border-color: var(--sg-line-2); color: var(--sg-ink-2); opacity: 1; } .go.danger:not(:disabled) { background: #B42318; border-color: #B42318; color: #fff; }
    @media (max-width: 640px) { form { padding: 22px; } }
  `],
})
export class CargoDialogComponent implements AfterViewInit, OnDestroy {
  title = input.required<string>();
  sub = input('');
  go = input.required<string>();
  back = input('Go back');
  blocked = input(false);
  busy = input(false);
  danger = input(false);
  error = input<string | null>(null);
  /** Something inside the form is open, such as a list: Escape then closes that (`escaped`) and not the form. */
  hold = input(false);
  readonly escaped = output<void>();
  readonly submitted = output<void>();
  readonly closed = output<void>();

  private readonly box = viewChild.required<ElementRef<HTMLDialogElement>>('box');
  private readonly opener = document.activeElement as HTMLElement | null;

  ngAfterViewInit(): void {
    const box = this.box().nativeElement;
    box.showModal();
    // The browser would start on Close; people start on the first question.
    box.querySelector<HTMLElement>('input, textarea, select')?.focus();
  }
  ngOnDestroy(): void { const o = this.opener; queueMicrotask(() => { if (o?.isConnected) o.focus(); }); }

  /** Escape. The parent takes the dialog away. */
  escape(e: Event): void {
    e.preventDefault();
    if (this.busy()) return;
    if (this.hold()) this.escaped.emit(); else this.closed.emit();
  }
  /** Chrome closes a dialog by itself on a second Escape. While it is saving it comes back, so the answer is not missed. */
  shut(): void { if (this.busy()) this.box().nativeElement.showModal(); else this.closed.emit(); }
  submit(e: Event): void { e.preventDefault(); if (!this.blocked() && !this.busy()) this.submitted.emit(); }
}
