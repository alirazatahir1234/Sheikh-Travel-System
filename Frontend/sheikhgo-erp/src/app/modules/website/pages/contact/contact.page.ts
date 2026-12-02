import { Component, ElementRef, OnInit, inject, signal } from '@angular/core';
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
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';
import { FieldErrorComponent, FieldErrorIdDirective, focusFirstInvalidField } from '../../shared/field-error/field-error';

@Component({
  selector: 'app-contact-page',
  standalone: true,
  imports: [ReactiveFormsModule, MatIconModule, WebsiteTranslatePipe, FieldErrorComponent, FieldErrorIdDirective],
  templateUrl: './contact.page.html',
  styleUrl: './contact.page.scss',
})
export class ContactPage implements OnInit {
  readonly brand = WEBSITE_BRAND;
  readonly contactPhones: readonly WebsiteContactPhone[] = WEBSITE_CONTACT_PHONES;
  officeAddress: string = WEBSITE_OFFICE_ADDRESS;
  readonly officeLocationLabel = WEBSITE_OFFICE_LOCATION_LABEL;
  readonly officeMapsUrl = WEBSITE_OFFICE_MAPS_URL;
  readonly officeMapsEmbedSrc: SafeResourceUrl;
  private readonly seo = inject(WebsiteSeoService);
  private readonly sanitizer = inject(DomSanitizer);

  constructor() {
    this.officeMapsEmbedSrc = this.sanitizer.bypassSecurityTrustResourceUrl(WEBSITE_OFFICE_MAPS_EMBED_URL);
  }
  private readonly leads = inject(WebsiteLeadsService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly fb = inject(FormBuilder);
  private readonly i18n = inject(WebsiteI18nService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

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
      this.status.set({ type: 'err', text: this.i18n.t('form.error.summary') });
      focusFirstInvalidField(this.form, this.host.nativeElement);
      return;
    }
    this.submitting.set(true);
    this.status.set(null);
    this.leads.contact(this.form.getRawValue()).subscribe({
      next: () => {
        this.submitting.set(false);
        this.status.set({ type: 'ok', text: 'Thanks — our team will get back to you shortly.' });
        this.form.reset({ interestedIn: 'Fleet Management', website: '' });
      },
      error: err => {
        this.submitting.set(false);
        this.status.set({
          type: 'err',
          text: err?.error?.message || 'Could not send your message. Please email us directly.',
        });
      },
    });
  }
}
