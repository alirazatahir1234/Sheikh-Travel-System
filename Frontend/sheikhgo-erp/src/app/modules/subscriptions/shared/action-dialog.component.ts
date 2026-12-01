import { ChangeDetectionStrategy, Component, HostListener, input, output } from '@angular/core';
import { ConsequencePreview } from '../../../core/subscription/subscription.models';
import { StatusChipComponent } from './status-chip.component';

/**
 * The one dialog pattern of S8: reason → options → a "What happens" preview computed by the API
 * → one button that names the object. The fields are projected; the preview box and the footer
 * are the same everywhere.
 */
@Component({
  selector: 'sgs-action-dialog',
  standalone: true,
  imports: [StatusChipComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="sgs sgs-backdrop" (mousedown)="onBackdrop($event)">
      <div class="sgs-dialog" [class.wide]="wide()" role="dialog" aria-modal="true" [attr.aria-label]="title()">
        <div class="head">
          <div class="head-row">
            <h2 class="title">{{ title() }}</h2>
            @if (status()) { <sgs-status-chip [status]="status()" /> }
          </div>
          @if (context()) { <p class="context">{{ context() }}</p> }
        </div>

        <div class="body">
          <ng-content />

          @if (showPreview()) {
            <div class="sgs-preview" aria-live="polite">
              <div class="ptitle">{{ preview()?.title || 'What happens' }}</div>
              @if (previewError()) {
                <div class="perror">{{ previewError() }}</div>
              } @else if (previewLoading() && !preview()) {
                <div class="pwait">Working it out…</div>
              } @else if (preview(); as box) {
                @for (line of box.lines; track $index) {
                  <div class="pline" [class.strong]="line.strong">
                    <span class="plabel">{{ line.label }}</span>
                    <span class="pvalue" [class.good]="line.tone === 'good'" [class.warn]="line.tone === 'warn'"
                          [class.bad]="line.tone === 'bad'">
                      @if (line.before) { {{ line.before }} → }{{ line.after }}
                    </span>
                  </div>
                }
                @for (note of box.notes; track $index) { <div class="pnote">• {{ note }}</div> }
              } @else {
                <div class="pwait">Fill in the fields to see what will happen.</div>
              }
            </div>
          }

          @if (error()) { <div class="sgs-error" role="alert">{{ error() }}</div> }
        </div>

        <div class="foot">
          <button type="button" class="sgs-btn" (click)="closed.emit()" [disabled]="busy()">Cancel</button>
          <button type="button" class="sgs-btn" [class.primary]="!danger()" [class.danger]="danger()"
                  (click)="confirmed.emit()" [disabled]="busy() || confirmDisabled()">
            {{ busy() ? 'Saving…' : confirmLabel() }}
          </button>
        </div>
      </div>
    </div>
  `
})
export class ActionDialogComponent {
  readonly title = input.required<string>();
  readonly context = input<string | null>(null);
  readonly status = input<string | null>(null);
  readonly confirmLabel = input('Save');
  readonly confirmDisabled = input(false);
  readonly danger = input(false);
  readonly busy = input(false);
  readonly wide = input(false);
  readonly error = input<string | null>(null);

  readonly showPreview = input(true);
  readonly preview = input<ConsequencePreview | null>(null);
  readonly previewLoading = input(false);
  readonly previewError = input<string | null>(null);

  readonly closed = output<void>();
  readonly confirmed = output<void>();

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (!this.busy()) this.closed.emit();
  }

  onBackdrop(event: MouseEvent): void {
    if (event.target === event.currentTarget && !this.busy()) this.closed.emit();
  }
}
