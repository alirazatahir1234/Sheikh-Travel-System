import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatIconModule } from '@angular/material/icon';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { ActivatedRoute } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { combineLatest } from 'rxjs';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsiteLeadsService } from '../../core/leads.service';
import { CORPORATE_SERVICES } from '../../core/corporate-content';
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

@Component({
  selector: 'app-contact-page',
  standalone: true,
  imports: [ReactiveFormsModule, MatIconModule, WebsiteTranslatePipe],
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
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  constructor() {
    this.officeMapsEmbedSrc = this.sanitizer.bypassSecurityTrustResourceUrl(WEBSITE_OFFICE_MAPS_EMBED_URL);
  }
  private readonly leads = inject(WebsiteLeadsService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly fb = inject(FormBuilder);

  readonly submitting = signal(false);
  readonly status = signal<{ type: 'ok' | 'err'; text: string } | null>(null);
  readonly enquiryIntent = signal<'contact' | 'consultation' | 'project' | 'quote'>('contact');
  readonly requestHeading = signal<string | null>(null);
  readonly requestLead = signal<string | null>(null);
  private readonly selectedInterest = signal('Other');

  readonly interests = [
    'Custom Software Development',
    'Web Application Development',
    'Mobile Application Development',
    'ERP & Enterprise Solutions',
    'AI & Machine Learning',
    'AI Automation',
    'API & Third-Party Integrations',
    'Cloud & DevOps',
    'UI/UX Design',
    'IT Consultancy',
    'Maintenance & Support',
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
    firstName: ['', [Validators.required, Validators.maxLength(80)]],
    lastName: ['', [Validators.required, Validators.maxLength(80)]],
    company: ['', [Validators.required, Validators.maxLength(160)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(200)]],
    phone: ['', Validators.maxLength(40)],
    country: ['', Validators.maxLength(80)],
    fleetSize: ['', Validators.maxLength(80)],
    interestedIn: ['Other', Validators.maxLength(120)],
    message: ['', [Validators.required, Validators.maxLength(4000)]],
    website: [''],
  });

  ngOnInit(): void {
    combineLatest([this.route.data, this.route.queryParamMap])
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(([data, query]) => {
        const requestedIntent = String(data['intent'] ?? query.get('intent') ?? '');
        const intent =
          requestedIntent === 'quote' || requestedIntent === 'consultation' || requestedIntent === 'project'
            ? requestedIntent
            : 'contact';
        const service = CORPORATE_SERVICES.find(item => item.slug === query.get('service'));
        const headings = {
          contact: null,
          consultation: 'Request a Consultation',
          project: 'Start a Software Project',
          quote: 'Request a Quote',
        } as const;
        const leads = {
          contact: null,
          consultation: 'Share your goals, current systems and constraints. Our team will help define a practical next step.',
          project: 'Tell us what you want to build, who it is for and what success would look like.',
          quote: 'Share your requested scope, relevant systems and preferred timeline so we can assess the next step.',
        } as const;

        this.enquiryIntent.set(intent);
        this.requestHeading.set(headings[intent]);
        this.requestLead.set(leads[intent]);
        this.selectedInterest.set(service?.title ?? 'Other');
        this.form.controls.interestedIn.setValue(this.selectedInterest());

        const title = headings[intent] ?? 'Contact SheikhGo Technologies';
        const description =
          leads[intent] ??
          'Contact SheikhGo Technologies for software engineering, AI innovation, enterprise solutions and product enquiries.';
        this.seo.set(title, description, intent === 'quote' ? '/request-a-quote' : '/contact');
      });

    this.content
      .getSettings()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((s: PublicWebsiteSettings | null) => {
        this.officeAddress = resolveWebsiteOfficeAddress(s?.address);
      });
  }

  validationMessage(control: AbstractControl): string | null {
      if (!control.touched) return null;
      if (control.hasError('required')) return 'This field is required.';
      if (control.hasError('email')) return 'Enter a valid email address.';
      const maxLength = control.getError('maxlength')?.requiredLength;
      return maxLength ? `Use no more than ${maxLength} characters.` : null;
  }

  submit(): void {
      this.form.markAllAsTouched();
      if (this.form.invalid) {
        this.status.set({ type: 'err', text: 'Please correct the highlighted fields before submitting.' });
        return;
    }
    this.submitting.set(true);
    this.status.set(null);
    const raw = this.form.getRawValue();
    const intentLabel = {
      contact: '',
      consultation: 'Consultation request',
      project: 'Software project inquiry',
      quote: 'Quote request',
    }[this.enquiryIntent()];
    const interestedIn = intentLabel ? `${intentLabel}: ${raw.interestedIn}` : raw.interestedIn;
    this.leads.contact({ ...raw, interestedIn }).subscribe({
      next: () => {
        this.submitting.set(false);
        this.status.set({ type: 'ok', text: 'Thanks — our team will get back to you shortly.' });
        this.form.reset({ interestedIn: this.selectedInterest(), website: '' });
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
