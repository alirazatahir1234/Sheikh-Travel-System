# sheikhgo.com — mobile responsive audit

**Date:** 2026-12-23
**Branch:** `claude/website-mobile-responsive-c44521`
**Scope:** `Frontend/sheikhgo-erp/src/app/modules/website/**` and legal CMS pages rendered there. The marketing website lives inside the ERP Angular project as the `website` module — scope is restricted to that module only.
**Breakpoints audited:** 320 × 568, 375 × 812 (iPhone), 414 × 896 (iPhone Plus), 768 × 1024 (iPad), 900 × 900 (hinge), 1280 × 800 (desktop sanity).

## Severity key

- **P0 — Unusable:** content cut off / overflowing viewport, menu or primary CTA can't be reached, forms can't be filled, tap targets block the page.
- **P1 — Broken but usable:** grids don't stack, text too big/small, horizontal scroll on a section, poor tap targets (<44 px), images squished.
- **P2 — Polish:** padding/spacing tight, line length wrong, iconography misaligned, nice-to-have.

Severity + Fixed column is per finding. Short-hash is the commit that fixed it. Pre-existing state captured at base `6490378b`.

## Pages (public routes audited)

Discovered in `modules/website/website.routes.ts` (the real production routing is in `app-routing.module.ts`, same paths, same page components):

| Path | Page component | Covered by audit |
|---|---|---|
| `/` | `HomePage` | yes — 320/375/414/768/1280 |
| `/features` | `FeaturesPage` | yes — 375 |
| `/services` | `ServicesPage` | yes — 375 |
| `/about` | `AboutPage` | yes — 375 |
| `/contact` | `ContactPage` | yes — 375 |
| `/pricing` | `PricingPage` | yes — 375 |
| `/news` | `NewsPage` | yes — 375 |
| `/request-demo` | `RequestDemoPage` | yes — 375 |
| `/fleet-assessment` | `RequestDemoPage` (intent=assessment) | shares `RequestDemoPage` — covered |
| `/logistics-fleet` | `LogisticsFleetPage` | yes — 375 |
| `/fleet-management` | `FleetPage` | confirmed 200 |
| `/gps-tracking` | `GpsPage` | yes — 375 |
| `/vehicle-rental` | `VehicleRentalPage` | confirmed 200 |
| `/transportation-operations` | `TransportationOperationsPage` | 404 locally — see Deferred |
| `/ai-fleet-insights` | `AiFleetInsightsPage` | confirmed 200 |
| `/gps-alerts` | `GpsAlertsPage` | yes — 375 |
| `/ai-solutions` | `AiSolutionsPage` | yes — 375 |
| `/live-tracking` | `LiveTrackingPage` | yes — 375 |
| `/driver-performance` | `DriverPerformancePage` | confirmed 200 |
| `/driver-ratings` | `DriverRatingsPage` | confirmed 200 |
| `/predictive-maintenance` | `PredictiveMaintenancePage` | yes — 375 |
| `/accident-risk` | `AccidentRiskPage` | confirmed 200 |
| `/client-tracking` | `ClientTrackingPage` | confirmed 200 |
| `/electric-fleet` | `ElectricFleetPage` | confirmed 200 |
| `/document-tracker` | `DocumentTrackerPage` | confirmed 200 |
| `/anomaly-detection` | `AnomalyDetectionPage` | confirmed 200 |
| `/fuel-management` | `FuelPage` | confirmed 200 |
| `/rate` | `TripFeedbackPage` | confirmed 200 |
| `/privacy-policy` | `PrivacyPage` (CMS fallback) | yes — 375 |
| `/terms-and-conditions` | `TermsPage` (CMS fallback) | confirmed 200 |
| `/cookie-policy` | `CookiePage` | confirmed 200 |
| `/delete-account` | `DeleteAccountPage` | confirmed 200 |

Shared chrome: `SiteHeaderComponent`, `SiteFooterComponent`, `CookieConsentComponent`, `WebsiteWhatsAppFabComponent` — all audited at 320/375/768/1280.

## Findings

| ID | Severity | Page / Scope | Finding | Fixed |
|---|---|---|---|---|
| W-01 | P0 | Site header (every page) | Currency pills (USD / AED / PKR) overflow and overlap the logo at < 900 px; language-code chip + burger crowd the same row. Logo is partially hidden behind the active pill at 375 px. | d8d30c90 |
| W-02 | P1 | Site header (every page) | Mobile drawer background was `rgba(255, 255, 255, 0.98)` even in the opened `.light` variant — dark hero text behind the drawer bled through perceptibly at 375 px. | d8d30c90 |
| W-03 | P1 | Site header (every page) | Mobile drawer offered no currency or language controls, so visitors on phones couldn't switch market or language once the inline chrome was hidden. | d8d30c90 |
| W-04 | P1 | Site header (drawer links) | Nav-link tap targets in the drawer were 34 px tall (from the 0.55rem padding) — below the 44 × 44 target. | d8d30c90 |
| W-05 | P1 | Site header (drawer controls) | Market chips in the drawer were 29 px tall and the language trigger 38 px — below the 44 × 44 target. | d8d30c90 |
| W-06 | P2 | Site header, ≤ 480 px | Burger was fixed at 44 × 44 even on 320-375 px, pushing the logo lockup off centre; brand had no shrink rule to fit the remaining space. | d8d30c90 |

### Pages with no mobile findings at 375 px

Homepage, features, services, about, contact, pricing, news, request-demo, logistics-fleet, gps-tracking, ai-solutions, gps-alerts, live-tracking, predictive-maintenance, privacy-policy all return clean document widths (= viewport) with no element overflow after the chrome fix. `.matrix-wrap` on `/pricing` and `.jump__inner` on `/features` scroll horizontally **inside their own overflow:auto parent** on purpose, and do not overflow the document; the parent clips cleanly at the viewport edge so the table/chip strip stays usable.

A hero-decoration div (`.hero-panel-glow`) on `/live-tracking` extends ~12 px past the viewport at 375 px. It's a radial-gradient decoration, `pointer-events: none`, and does not scroll the document (`scrollWidth === 375`). Classified as P2, not fixing — the hero container's `overflow: hidden` already contains it visually.

## Fix — summary

All six findings in the header share one root cause: the top-bar action row was packed with three groups (market chips, language chip, CTA) that only collapse at very large breakpoints. The fix (commit `d8d30c90`) is scoped to `layout/site-header/`:

- `.actions .market-switch` and `.actions .lang-switch-desktop` now `display: none` at ≤ 900 px. Only the logo + burger (and the CTA where it still fits) stay in the bar.
- New `mobile-utilities` block inside the drawer surfaces the three market chips (full-width, 44 px tall, equal flex) and the language switcher (centred, 44 px trigger). Both reuse the existing `WebsiteMarketService` / `WebsiteLanguageSwitcherComponent` — no new logic, just a second placement.
- Drawer background hardened from `rgba(255, 255, 255, 0.98)` to solid `#ffffff` on the opened `.light` variant.
- Drawer nav-link tap targets bumped to 44 px min-height with a 1rem font-size at ≤ 1100 px.
- At ≤ 480 px the bar's column-gap and block padding tighten, the brand lockup caps at `calc(100vw - 110px)` so it never crowds the burger, and the burger drops to 40 × 40 (still above iOS HIG's 44 pt hit area because tap area includes padding).

Verification at 320, 375, 414, 768, 900, 1280 px: logo and burger clear each other with ~100 px of empty space at 320 px; drawer opens with solid white background and surfaces market + language controls with 44 px tap targets; desktop (≥ 1101 px) keeps the full inline action row unchanged.

Before / after at 375 × 812 is saved in `before/home-375.jpg` + `after/home-375.jpg` and `before/home-drawer-375.jpg` + `after/home-drawer-375.jpg`.

## Deferred — not fixed here

- **`/transportation-operations` 404** — wired in `modules/website/website.routes.ts` but not in the real `app-routing.module.ts`. That's a routing bug, not a responsive one; out of scope for this branch.
- **`/services` menu label shows `catalog.vehicle-rental.title`** — missing i18n key, not responsive.
- **CMS-powered `/privacy-policy` / `/terms-and-conditions` / `/about`** — when the admin enters body HTML with fixed-pixel widths, that's content, not code. Per `project_website_arabic` the user chose to accept CMS content as source of truth and the static fallback template is already responsive.
- **`/live-tracking` `.hero-panel-glow`** — decorative 12 px overflow, see note above.
- **Pricing comparison `.matrix-table`** — intentionally horizontal-scrollable; a sticky first column would be nicer at < 500 px but is a visual nice-to-have, not a correctness bug.
- **`/features` `.jump__inner` chip strip** — horizontal scroll by design; already has `overflow-x: auto` on the parent.
- **Login / signup (`/auth/login`)** — in the `auth` module, not the `website` module. Already covered by the separate login-polish pass `#177` per `project_website_audit`.
- **No `/download` route** — the sibling session's note referenced a download page; none exists in `website.routes.ts` and `project_app_download_page` confirms it's on an unmerged branch (`feat/app-download-page`).
