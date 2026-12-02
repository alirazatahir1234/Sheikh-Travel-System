import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatIconModule } from '@angular/material/icon';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsiteLeadsService } from '../../core/leads.service';
import {
  WEBSITE_BRAND,
  WEBSITE_CONTACT_PHONES,
  WEBSITE_OFFICE_ADDRESS,
  WEBSITE_OFFICE_LOCATION_LABEL,
  WEBSITE_OFFICE_MAPS_EMBED_URL,
  WEBSITE_OFFICE_MAPS_URL,
  WebsiteContactPhone,
  resolveWebsiteOfficeAddress,
} from '../../core/brand';
import { PublicWebsiteSettings, WebsitePublicContentService } from '../../core/website-public-content.service';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';
import { WebsiteI18nService } from '../../core/website-i18n.service';

@Component({
  selector: 'app-contact-page',
  standalone: true,
  imports: [ReactiveFormsModule, MatIconModule, WebsiteTranslatePipe],
  templateUrl: './contact.page.html',
  styleUrl: './contact.page.scss',
})
export class ContactPage implements OnInit {

  /** The country label on a phone number and the office address are display-only. */
  phoneLabel(phone: { label: string }): string {
    const slug = phone.label.toLowerCase().replace(/[^a-z0-9]+/g, '-');
    return this.i18n.t(`country.${slug}`, phone.label);
  }

  get localisedAddress(): string {
    return this.i18n.t('brand.officeAddress', this.officeAddress);
  }
  readonly brand = WEBSITE_BRAND;
  readonly contactPhones: readonly WebsiteContactPhone[] = WEBSITE_CONTACT_PHONES;
  officeAddress: string = WEBSITE_OFFICE_ADDRESS;
  readonly officeLocationLabel = WEBSITE_OFFICE_LOCATION_LABEL;
  readonly officeMapsUrl = WEBSITE_OFFICE_MAPS_URL;
  readonly officeMapsEmbedSrc: SafeResourceUrl;
  private readonly seo = inject(WebsiteSeoService);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly i18n = inject(WebsiteI18nService);

  constructor() {
    this.officeMapsEmbedSrc = this.sanitizer.bypassSecurityTrustResourceUrl(WEBSITE_OFFICE_MAPS_EMBED_URL);
  }
  private readonly leads = inject(WebsiteLeadsService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly fb = inject(FormBuilder);

  readonly submitting = signal(false);
  readonly status = signal<{ type: 'ok' | 'err'; text: string } | null>(null);

  readonly interests = [
    'Fleet Management',
    'GPS Tracking',
    'GPS Alerts',
    'Vehicle Rental',
    'Travel Management',
    'Trip Management',
    'Reports',
    'Enterprise',
    'AI',
    'Other',
  ];


  /**
   * The option value is submitted to the CRM, so it stays English; only the
   * label the visitor reads is translated.
   */
  interestLabel(option: string): string {
    const slug = option.toLowerCase().replace(/[^a-z0-9]+/g, '-');
    return this.i18n.t(`form.interest.${slug}`, option);
  }

  readonly form = this.fb.nonNullable.group({
    firstName: ['', Validators.required],
    lastName: ['', Validators.required],
    company: ['', Validators.required],
    email: ['', [Validators.required, Validators.email]],
    phone: [''],
    country: [''],
    fleetSize: [''],
    interestedIn: ['Fleet Management'],
    message: ['', Validators.required],
    website: [''],
  });

  ngOnInit(): void {
    this.seo.set('Contact', 'Contact SheikhGo sales and support for fleet and travel management.', '/contact');
    this.content.getSettings().subscribe((s: PublicWebsiteSettings | null) => {
      this.officeAddress = resolveWebsiteOfficeAddress(s?.address);
    });
  }

  submit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.status.set({
        type: 'err',
        text: this.i18n.t('form.errRequired', 'Please complete the required fields.'),
      });
      return;
    }
    this.submitting.set(true);
    this.status.set(null);
    this.leads.contact(this.form.getRawValue()).subscribe({
      next: () => {
        this.submitting.set(false);
        this.status.set({
          type: 'ok',
          text: this.i18n.t('form.okContact', 'Thanks — our team will get back to you shortly.'),
        });
        this.form.reset({ interestedIn: 'Fleet Management', website: '' });
      },
      error: err => {
        this.submitting.set(false);
        this.status.set({
          type: 'err',
          text:
            err?.error?.message ||
            this.i18n.t('form.errContact', 'Could not send your message. Please email us directly.'),
        });
      },
    });
  }
}
