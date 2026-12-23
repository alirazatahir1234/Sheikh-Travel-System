# sheikhgo.com — mobile responsive audit

**Date:** 2026-12-23
**Branch:** `claude/website-mobile-responsive-c44521`
**Scope:** `Frontend/sheikhgo-erp/src/app/modules/website/**` and the legal CMS pages rendered inside that module's shell. The marketing website lives inside the ERP Angular project as the `website` module — scope is restricted to that module only (ERP, Flutter and Backend not touched).

**Breakpoints audited:** 320 × 568, 375 × 812 (iPhone), 414 × 896 (iPhone Plus), 768 × 1024 (iPad), 1280 × 800 (desktop sanity).

Pre-existing state captured at base `6490378b`. Fix hashes point to commits on this branch.

## Audit method

For each public route an automated scanner (`window.__runAudit`, defined inline during the session) walked the DOM at the target viewport and reported:

- Document scroll width vs. viewport width (overflow anywhere → fails).
- Any visible element whose bounding box extends past the viewport without an `overflow: auto/scroll/hidden` ancestor (horizontal scroll trap or clipped text).
- Standalone buttons / CTAs smaller than 40 × 40 px (iOS HIG tap target).
- Text under 12 px.
- Form fields narrower than 240 px.
- `<img>` whose rendered aspect ratio differs from natural by > 30 % without `object-fit: cover/contain` (squished images).

Visual confirmation for every route captured at 375 × 812 under `docs/mobile-responsive/website/per-page-375/`.

Honeypot anti-spam fields (`formcontrolname="website"`, `tabindex="-1"`) are intentionally invisible and are excluded from the "narrow field" count.

## Severity key

- **P0 — Unusable:** content cut off / overflowing viewport, menu or primary CTA can't be reached, forms can't be filled, tap targets block the page.
- **P1 — Broken but usable:** grids don't stack, text too big/small, horizontal scroll on a section, poor tap targets (< 44 px), images squished, hero image bleeds through heading making copy illegible.
- **P2 — Polish:** padding/spacing tight, line length wrong, iconography misaligned, nice-to-have.

## Per-page findings

Listed in route-declaration order. "Findings" counts only what remains at base before the fix; "proof" is the after-state at 375 × 812.

### `/` — HomePage

- P0: 0 · P1: 0 · P2: 0 (new; header + footer fixes applied globally via shared chrome)
- Shared chrome findings fixed globally — see **Site header** and **Site footer** sections below.
- Proof: `website/per-page-375/home.jpg`

### `/features` — FeaturesPage

- P0: 0 · P1: 0 · P2: 0
- `.jump__inner` horizontal scroll chip strip inside `overflow-x: auto` parent — intentional, kept.
- Proof: `website/per-page-375/features.jpg`

### `/services` — ServicesPage

- P0: 0 · P1: 0 · P2: 0
- Known i18n issue: one service tile shows raw key `catalog.vehicle-rental.title` in English — missing translation. Not a responsive bug; recorded in Deferred.
- Proof: `website/per-page-375/services.jpg`

### `/about` — AboutPage

- P0: 0 · P1: 0 · P2: 0
- Proof: `website/per-page-375/about.jpg`

### `/contact` — ContactPage

- P0: 0 · P1: 0 · P2: 0
- All 7 form fields render 285 × 56 at 375 px (well above the 44 px tap-target floor); honeypot field excluded.
- Proof: `website/per-page-375/contact.jpg`

### `/pricing` — PricingPage

- **P1 → fixed `5b465fb7`**: `.market-btn` (USD/AED/PKR) chips were 52 × 35 — below 44 px. Fix lifts them to 59 × 44 at ≤ 768 px.
- **P1 → fixed `5b465fb7`**: `.billing-switch` (Monthly/Annual toggle) was 52 × 26. Fix lifts it to 68 × 44 at ≤ 768 px with a proportionally larger knob.
- Desktop (≥ 769 px) kept at original dimensions.
- Before / after at 375 px: `website/before/pricing-switches-375.jpg` → `website/after/pricing-switches-375.jpg`.
- Desktop sanity (1280 px): `website/after/pricing-desktop-1280.jpg`.
- Proof: `website/per-page-375/pricing.jpg`

### `/news` — NewsPage

- P0: 0 · P1: 0 · P2: 0
- Proof: `website/per-page-375/news.jpg`

### `/request-demo` — RequestDemoPage

- P0: 0 · P1: 0 · P2: 0
- Form fields render 285 × 56 at 375 px; honeypot excluded.
- Proof: `website/per-page-375/request-demo.jpg`

### `/fleet-assessment` — RequestDemoPage (intent=assessment)

- P0: 0 · P1: 0 · P2: 0
- Shares the `RequestDemoPage` component with an alternate intent; layout identical.
- Proof: `website/per-page-375/fleet-assessment.jpg`

### `/logistics-fleet` — LogisticsFleetPage

- P0: 0 · P1: 0 · P2: 0
- Proof: `website/per-page-375/logistics-fleet.jpg`

### `/fleet-management` — FleetPage

- P0: 0 · P1: 0 · P2: 0
- Proof: `website/per-page-375/fleet-management.jpg`

### `/gps-tracking` — GpsPage

- P0: 0 · P1: 0 · P2: 0
- Proof: `website/per-page-375/gps-tracking.jpg`

### `/vehicle-rental` — VehicleRentalPage

- P0: 0 · P1: 0 · P2: 0
- Hero uses `.page-hero-cinematic` with a backdrop mockup image — see **Shared `.page-hero-cinematic` fix** below.
- Proof: `website/per-page-375/vehicle-rental.jpg`

### `/transportation-operations` — TransportationOperationsPage

- P0: 0 · P1: 0 · P2: 0
- Page renders fine at 375 (earlier audit's "404 locally" note was stale — the route resolves correctly through the SPA router now).
- Hero uses `.page-hero-cinematic` — see shared hero fix.
- Proof: `website/per-page-375/transportation-operations.jpg`

### `/ai-fleet-insights` — AiFleetInsightsPage

- P0: 0 · P1: 0 · P2: 0
- Hero uses `.page-hero-cinematic` — see shared hero fix.
- Proof: `website/per-page-375/ai-fleet-insights.jpg`

### `/gps-alerts` — GpsAlertsPage

- P0: 0 · P1: 0 · P2: 0
- Proof: `website/per-page-375/gps-alerts.jpg`

### `/ai-solutions` — AiSolutionsPage

- P0: 0 · P1: 0 · P2: 0
- Proof: `website/per-page-375/ai-solutions.jpg`

### `/live-tracking` — LiveTrackingPage

- **P1 → fixed `5b465fb7`**: `.btn-compact` CTAs in the mobile-app promo section ("Watch mobile promo" 171 × 36 and "Request a Demo" 140 × 36) were below 44 px. Fix lifts them to 176 × 44 and 145 × 44 at ≤ 768 px.
- **P1 → fixed `5b465fb7`** (shared `.page-hero-cinematic`): mockup backdrop ("MOVING / PARKED / IDLE" counters + map) bled through the hero heading at mobile widths because the right-side gradient stop sat at 35 % opacity.
- The decorative `.hero-panel-glow` ~12 px overflow noted in the prior audit is `pointer-events: none`, contained by the hero's own `overflow: hidden`, and does not scroll the document — kept as P2 polish.
- Before / after at 375 px: `website/before/live-tracking-ctas-375.jpg` → `website/after/live-tracking-ctas-375.jpg`.
- Proof: `website/per-page-375/live-tracking.jpg`

### `/driver-performance` — DriverPerformancePage

- **P1 → fixed `5b465fb7`** (shared `.page-hero-cinematic`): mockup backdrop bled through hero heading.
- Proof: `website/per-page-375/driver-performance.jpg`

### `/driver-ratings` — DriverRatingsPage

- **P1 → fixed `5b465fb7`** (shared `.page-hero-cinematic`): same hero-bleed pattern.
- Proof: `website/per-page-375/driver-ratings.jpg`

### `/predictive-maintenance` — PredictiveMaintenancePage

- **P1 → fixed `5b465fb7`** (shared `.page-hero-cinematic`): same hero-bleed pattern.
- Proof: `website/per-page-375/predictive-maintenance.jpg`

### `/accident-risk` — AccidentRiskPage

- **P1 → fixed `5b465fb7`** (shared `.page-hero-cinematic`): same hero-bleed pattern.
- Proof: `website/per-page-375/accident-risk.jpg`

### `/client-tracking` — ClientTrackingPage

- **P1 → fixed `5b465fb7`** (shared `.page-hero-cinematic`): most pronounced instance — a live-map mockup with legible "MOVING 0 / PARKED 0 / IDLE 1" counters was rendering through the hero copy at 35 % opacity.
- Proof: `website/per-page-375/client-tracking.jpg`

### `/electric-fleet` — ElectricFleetPage

- **P1 → fixed `5b465fb7`** (shared `.page-hero-cinematic`): same hero-bleed pattern ("PKR 47,880 / 56.7 L" mockup numbers were readable through hero).
- Proof: `website/per-page-375/electric-fleet.jpg`

### `/document-tracker` — DocumentTrackerPage

- **P1 → fixed `5b465fb7`** (shared `.page-hero-cinematic`): same hero-bleed pattern.
- Proof: `website/per-page-375/document-tracker.jpg`

### `/anomaly-detection` — AnomalyDetectionPage

- **P1 → fixed `5b465fb7`** (shared `.page-hero-cinematic`): same hero-bleed pattern (anomaly counters mockup).
- Proof: `website/per-page-375/anomaly-detection.jpg`

### `/fuel-management` — FuelPage

- **P1 → fixed `5b465fb7`** (shared `.page-hero-cinematic`): same hero-bleed pattern (fuel telemetry mockup).
- Proof: `website/per-page-375/fuel-management.jpg`

### `/privacy-policy` — PrivacyPage (CMS)

- **P1 → fixed `8fc23442`**: legal grid `.legal-cols { grid-template-columns: 1fr }` wasn't shrinking below content min-content — body text container measured 603 × 561 inside a 343 px viewport parent, so CMS prose clipped off-screen on the right (text like "Information we collect" visible but following paragraph cut). Fix swaps to `minmax(0, 1fr)` and adds `min-width: 0; max-width: 100%` on children.
- The hero shows a remote marketing banner image (`sheikhgo-media.sheikhgo.workers.dev/.../privacy-hero.png`) that fails to load in this environment; alt text renders — a 404 on the asset, not a responsive bug.
- CMS body jams `<strong>Information we collect</strong>` against the next paragraph with no spacing — CMS content issue per `project_website_arabic`; out of scope.
- Proof: `website/per-page-375/privacy-policy.jpg`

### `/terms-and-conditions` — TermsPage (CMS)

- **P1 → fixed `8fc23442`**: same `.legal-cols` grid overflow as privacy-policy — fix applies through the same change.
- Proof: `website/per-page-375/terms-and-conditions.jpg`

### `/cookie-policy` — CookiePage

- **P0 → fixed `8fc23442`**: `.cookie-layout` grid single-column mode let children size to their min-content (`.cookie-nav nav` with `white-space: nowrap`), which computed the column at 603 px against a 343 px container. All three panels (nav / main / help) overflowed — nav tabs row ran "Privacy Policy · Cookie Policy · Terms & C…" clipped, body copy was cut mid-sentence on the right. Fix swaps to `minmax(0, 1fr)` and adds `min-width: 0; max-width: 100%` on `.cookie-nav`, `.cookie-main`, `.cookie-help`, `.cookie-help-card`.
- After the fix the nav tabs become a horizontal-scroll chip row (expected — `.cookie-nav nav` has `overflow-x: auto` in the mobile media), body copy wraps cleanly, and Contact Us card renders in full.
- Proof: `website/per-page-375/cookie-policy.jpg`

### `/delete-account` — DeleteAccountPage

- **P1 → fixed `8fc23442`**: `.delete-layout` had the same `grid-template-columns: 1fr` pattern as the other legal pages. Even though no overflow was reaching the document width (clipped by shell `overflow: hidden`), form rows and CMS text were subject to the same min-content-trap risk. Preventative fix applies `minmax(0, 1fr)` + `min-width: 0; max-width: 100%` on children.
- Proof: `website/per-page-375/delete-account.jpg`

## Shared chrome — fixes applied globally

Four fixes land in shared components and benefit every page.

### Site header (`layout/site-header/`) — fixed `195fa326`

- **P0** W-01: currency pills (USD / AED / PKR) overflowed and overlapped the logo at < 900 px.
- **P1** W-02: mobile drawer background `rgba(255, 255, 255, 0.98)` let hero text bleed through at 375 px.
- **P1** W-03: mobile drawer offered no currency or language controls once the inline chrome was hidden.
- **P1** W-04: drawer nav-link tap targets were 34 px tall (below 44 px).
- **P1** W-05: market chips in the drawer were 29 px tall, language trigger 38 px (below 44 px).
- **P2** W-06: burger was fixed at 44 × 44 at ≤ 480 px, crowding the logo.
- Before / after at 375 px: `website/before/home-375.jpg` → `website/after/home-375.jpg`; drawer: `website/before/home-drawer-375.jpg` → `website/after/home-drawer-375.jpg`.

### Site footer (`layout/site-footer/`) — fixed `5b465fb7`

- **P2** → fixed: every footer link + the Cookie Settings button rendered at ~39 px tall (below 44 px). Fix applies `min-height: 44px` and 0.7rem vertical padding to all `a` + `.footer-text-btn` elements at ≤ 768 px, so the single-column mobile footer keeps its rhythm while every row is tappable.

### Shared `.page-hero-cinematic` backdrop — fixed `5b465fb7`

- **P1** → fixed across 10 pages (`live-tracking`, `driver-performance`, `driver-ratings`, `predictive-maintenance`, `accident-risk`, `client-tracking`, `electric-fleet`, `document-tracker`, `anomaly-detection`, `fuel-management`, plus `vehicle-rental`, `transportation-operations`, `ai-fleet-insights` which also use the class).
- On desktop the gradient fades 92 % → 35 % left-to-right so the mockup image shows only beside the hero copy; on mobile the copy spans the full width so the 35 % right-stop let the mockup bleed through headings (counters / numbers / UI chrome readable through "Live Tracking" / "Driver performance" etc.).
- Fix overrides the `::before` background at ≤ 768 px to use a solid-looking vertical tint (0.985 → 0.97) so the mockup renders as a faint texture only. Desktop (≥ 769 px) retains the original cinematic look.

### Shared legal grids (`.cookie-layout`, `.legal-cols`, `.delete-layout`) — fixed `8fc23442`

- **P0** (`/cookie-policy`) + **P1** (`/privacy-policy`, `/terms-and-conditions`, `/delete-account`): all three legal pages used `grid-template-columns: 1fr` at their mobile breakpoint, which lets the implicit `min-width: auto` on grid items stretch the column to the largest child's intrinsic width — in this case the `white-space: nowrap` nav chips. Result: columns measured 600+ px against a 343 px container and cut the body text off-screen on the right.
- Fix swaps to `minmax(0, 1fr)` on the layout and adds `min-width: 0; max-width: 100%` on the grid children so they can shrink below content min-content.

## Fix commit map

| Commit | Scope | Files |
|---|---|---|
| `195fa326` | Site header + drawer (W-01..W-06) | `site-header.component.{html,scss}` + `.claude/launch.json` dev-server entry |
| `ed0c6582` | Audit doc commit-hash cross-link | `website-audit.md` |
| `5b465fb7` | Pricing switcher tap targets, live-tracking CTAs, cinematic hero bleed, footer tap targets | `pricing.page.scss`, `mobile-app-promo.component.scss`, `site-footer.component.scss`, `website-premium.scss` |
| `8fc23442` | Legal pages — grid-shrink fix + per-page audit doc rewrite | `cookie.page.scss`, `privacy.page.scss`, `delete-account.page.scss`, `website-audit.md`, per-page screenshots |

## Internationalisation sanity (Arabic / RTL)

Switched the site to `ar` via `localStorage.setItem('sheikhgo.website.lang', 'ar')`, reloaded, and re-ran the overflow scan at 375 × 812 across `/`, `/features`, `/pricing`, `/contact`, `/about`, `/cookie-policy`, `/delete-account`, `/privacy-policy`. Zero overflow findings. `<html dir="rtl" lang="ar">` is set correctly, header mirrors (burger moves to the left of the logo), and the pricing switcher stays within the viewport at 44 px tap targets.

Proof: `website/per-page-375/home-ar-rtl.jpg`, `website/per-page-375/pricing-ar-rtl.jpg`.

## Breakpoint sweep summary

Full-route overflow scans (31 public routes) after fixes:

| Breakpoint | Overflow findings | Tap-target findings | Notes |
|---|---|---|---|
| 320 × 568 | 0 | 0 | baseline ok |
| 375 × 812 | 0 | 0 | primary audit viewport |
| 414 × 896 | 0 | 0 | full-route sweep passed |
| 768 × 1024 | 0 | — | tablet |
| 1280 × 800 | 0 | — | desktop sanity on `/pricing` — inline nav + market + lang + CTA all visible, switcher stays at original small size |

## Deferred — not fixed here

These are known to exist but are out of scope for a mobile-responsive pass on the `website` module.

- **Services page `catalog.vehicle-rental.title` raw key** — missing i18n key, not responsive.
- **CMS content on `/privacy-policy` / `/terms-and-conditions`** — jammed strong/p structure comes from the admin's HTML body; per `project_website_arabic` the user chose to accept CMS content as source of truth.
- **`/privacy-policy` hero banner 404** — remote asset (`sheikhgo-media.sheikhgo.workers.dev/.../privacy-hero.png`) fails to load in the dev environment; alt text renders as a fallback.
- **`/live-tracking` `.hero-panel-glow` 12 px overflow** — decorative, `pointer-events: none`, contained by hero `overflow: hidden`, does not scroll the document.
- **Pricing comparison `.matrix-table`** — intentionally horizontal-scrollable within an `overflow-x: auto` parent.
- **`/features` `.jump__inner` chip strip** — horizontal-scrollable by design.
- **`/auth/login` + signup** — in the separate `auth` module, outside `website` scope; already covered by login-polish PR `#177` per `project_website_audit`.
- **No `/download` route in the website module** — exists on an unmerged branch (`feat/app-download-page` per `project_app_download_page`).
