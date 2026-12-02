import { Component, Input, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { WebsiteI18nService } from '../core/website-i18n.service';

/** The default copy, kept here so the component can tell a default from an override. */
const CTA_BAND_DEFAULTS = {
  title: "Ready to build what's next?",
  lead: 'Partner with SheikhGo Technologies for software, AI, and digital products that move your business forward.',
  primary: 'Request a Quote',
  secondary: 'Contact Us →',
} as const;

@Component({
  selector: 'app-cta-band',
  standalone: true,
  imports: [RouterLink],
  template: `
    <section class="cta-band">
      <div class="cta-bg" aria-hidden="true"></div>
      <div class="container inner">
        <div class="copy">
          <h2>{{ tr('title', title) }}</h2>
          <p>{{ tr('lead', lead) }}</p>
        </div>
        <div class="actions">
          <a [routerLink]="primaryUrl" class="btn btn-primary">{{ tr('primary', primaryText) }}</a>
          <a [routerLink]="secondaryUrl" class="btn btn-ghost">{{ tr('secondary', secondaryText) }}</a>
        </div>
      </div>
    </section>
  `,
  styles: `
    .cta-band {
      position: relative;
      overflow: hidden;
      padding: clamp(4.5rem, 8vw, 6.5rem) 0;
      color: #fff;
    }
    .cta-bg {
      position: absolute;
      inset: 0;
      background:
        linear-gradient(105deg, rgba(6, 47, 50, 0.94) 0%, rgba(8, 43, 56, 0.82) 48%, rgba(8, 201, 151, 0.35) 100%),
        radial-gradient(circle at 85% 40%, rgba(8, 201, 151, 0.22), transparent 42%),
        linear-gradient(135deg, #062f32, #082b38 55%, #005f49);
    }
    .inner {
      position: relative;
      z-index: 1;
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 2.5rem;
      flex-wrap: wrap;
    }
    .copy {
      max-width: 36rem;
    }
    h2 {
      font-size: var(--type-section-title, clamp(2.25rem, 3.6vw, 2.75rem));
      margin-bottom: 0.85rem;
      max-width: 16ch;
      line-height: 1.12;
    }
    p {
      color: rgba(255, 255, 255, 0.78);
      font-size: var(--type-section-lead, 1.125rem);
      line-height: 1.65;
      max-width: 46ch;
    }
    .actions {
      display: flex;
      gap: 0.85rem;
      flex-wrap: wrap;
    }
    .actions .btn {
      font-size: var(--type-btn, 0.9375rem);
      padding: 0.95rem 1.55rem;
    }
    @media (max-width: 720px) {
      .inner {
        flex-direction: column;
        align-items: flex-start;
      }
      h2 {
        max-width: none;
      }
    }
  `,
})
export class CtaBandComponent {
  private readonly i18n = inject(WebsiteI18nService);

  @Input() title: string = CTA_BAND_DEFAULTS.title;
  @Input() lead: string = CTA_BAND_DEFAULTS.lead;
  @Input() primaryText: string = CTA_BAND_DEFAULTS.primary;
  @Input() primaryUrl = '/request-demo';
  @Input() secondaryText: string = CTA_BAND_DEFAULTS.secondary;
  @Input() secondaryUrl = '/contact';

  /**
   * Translates only the default copy. A page that passes its own text has already
   * translated it (or deliberately wants that exact string), so it is left alone.
   */
  tr(slot: keyof typeof CTA_BAND_DEFAULTS, value: string): string {
    return value === CTA_BAND_DEFAULTS[slot] ? this.i18n.t(`ctaBand.${slot}`, value) : value;
  }
}
