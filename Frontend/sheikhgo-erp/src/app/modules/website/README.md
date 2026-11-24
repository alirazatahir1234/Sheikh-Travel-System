# SheikhGo public website

Marketing pages live in this Angular website module and are registered in `app-routing.module.ts`.
The corporate website and the authenticated Nexus operations area retain distinct route shells in the
current shared Angular/Vercel deployment. Public marketing routes use `WebsiteShellComponent`; sign-in
and operational routes remain behind the existing ERP/auth guards.

| Audience | URL |
|----------|-----|
| Guests | `/`, `/about`, `/services`, `/services/:slug`, `/products`, `/industries`, `/portfolio`, `/insights`, `/contact`, `/request-a-quote`, `/request-demo`, `/fleet-assessment` |
| Nexus product pages | `/nexus`, `/fleet-management`, `/gps-tracking`, `/vehicle-rental`, `/transportation-operations`, `/ai-fleet-insights`, `/features`, `/pricing` |
| Everyone | `/live-tracking`, `/gps-alerts`, `/ai-solutions`, `/privacy-policy`, `/delete-account`, `/terms-and-conditions`, `/cookie-policy` |
| Auth | `/auth/login`, `/auth/forgot-password`, `/auth/reset-password` |

Signed-in users hitting `/` are redirected to `/dashboard`. Signed-in users get the ERP `/gps-tracking` module; guests get the marketing GPS page.

`/nexus` is the SheikhGo Nexus product landing page. `/services` is the corporate services directory;
`/services/:slug` provides service-specific content and consultation/quote links. `/services#<legacy-nexus-anchor>`
continues to forward to the corresponding Nexus section for older links.

The public lead forms keep the existing `/public/contact` and `/public/request-demo` API contracts.
Contact, consultation, project and quote requests use the contact endpoint; request-a-demo and fleet
assessment use the existing demo endpoint. Intent and selected service are carried in the existing
CRM fields rather than introducing an API contract change.

`core/corporate-content.ts` is the source for service, product, industry, portfolio and Nexus compatibility
copy. Compatibility with third-party GPS devices is validated per model and deployment; the website does
not make blanket hardware or certification claims.

## Channel C — solution pages

Buyer-facing pages (target customer → problem → features → next step). Primary CTA **Book a Demo** (`/request-demo`); secondary **Request a Fleet Assessment** (`/fleet-assessment`).

| Page | Path |
|------|------|
| Fleet Management Software | `/fleet-management` |
| GPS Vehicle Tracking | `/gps-tracking` |
| Vehicle Rental Management | `/vehicle-rental` |
| Transportation Operations | `/transportation-operations` |
| AI Fleet Insights | `/ai-fleet-insights` |
| Book a Demo | `/request-demo` |
| Fleet Assessment | `/fleet-assessment` |

Copy source: `core/channel-c-solutions.ts`. Shared layout: `shared/solution-landing/`.

Rental page messaging is honest: ERP Vehicle Rental (rates/bookings/availability) plus fleet GPS — operator workspace, not a consumer marketplace.

The `/insights` route contains original software-delivery, integration-planning and responsible-AI guidance.
It replaces the previous placeholder announcement cards. `/news` remains a redirect for older links.

## SEO

| Asset | Location |
|-------|----------|
| `robots.txt` | `public/robots.txt` → `https://www.sheikhgo.com/robots.txt` |
| `sitemap.xml` | `public/sitemap.xml` → `https://www.sheikhgo.com/sitemap.xml` |
| Default meta / OG | `src/index.html` |
| Per-route title, description, OG, canonical | `core/seo.service.ts` |

## Languages (EN · AR · DE)

Marketing chrome and primary page heroes use lightweight i18n (no Angular `$localize` yet):

| Piece | Location |
|-------|----------|
| Dictionaries | `core/i18n/messages.en.ts`, `messages.ar.ts`, `messages.de.ts` |
| Service | `core/website-i18n.service.ts` — `t(key)`, `setLanguage()`, `localStorage` key `sheikhgo.website.lang` |
| Pipe | `shared/website-translate.pipe.ts` — `{{ 'nav.home' \| wsTranslate }}` |
| Switcher | `shared/website-language-switcher/` — header desktop + mobile |

Arabic sets `document.documentElement.dir = 'rtl'` and `lang="ar"`. English remains the fallback for missing keys.

## Analytics (GA4 + optional Plausible)

Scripts load only when:

1. A valid ID/domain is configured, and  
2. The visitor accepts **analytics** cookies.

### Configure IDs (Ali)

| Variable | Example | Where |
|----------|---------|--------|
| `GOOGLE_ANALYTICS_MEASUREMENT_ID` | `G-XXXXXXXXXX` | Vercel / CI env, or `.env.local`, or Website CMS → Analytics ID |
| `PLAUSIBLE_DOMAIN` | `www.sheikhgo.com` | Vercel / CI / `.env.local` (hostname only) |
| `PLAUSIBLE_SCRIPT_SRC` | optional | Self-hosted Plausible script URL |

Build inject: `scripts/inject-maps-env.mjs` patches `environment*.ts` then restores empty placeholders after build — **never commit live measurement IDs**.

Local: copy `.env.example` → `.env.local` or `environment.secrets.local.ts.example` → `environment.secrets.local.ts` (gitignored).

**GA4:** [Google Analytics](https://analytics.google.com/) → Admin → property for `www.sheikhgo.com` → Web data stream → Measurement ID (`G-…`).

**Plausible:** add site `www.sheikhgo.com`, set `PLAUSIBLE_DOMAIN=www.sheikhgo.com` on Vercel Production.

### Conversion events (before paid traffic)

| Event | When |
|-------|------|
| `cta_book_demo_click` | Book a Demo CTA on solution pages |
| `cta_fleet_assessment_click` | Fleet Assessment CTA on solution pages |
| `demo_request_submit` | Successful `/request-demo` form |
| `fleet_assessment_submit` | Successful `/fleet-assessment` form |
| `mobile_promo_video_open` / `mobile_app_store_click` | Existing mobile promo |

Events fire to GA4 (`gtag`) and Plausible when each provider is enabled.
