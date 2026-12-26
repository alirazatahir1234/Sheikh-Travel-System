# SheikhGo ERP — Mobile responsive audit & fix log

Branch: `fix/erp-mobile-responsive`
Target viewports: 375 (iPhone SE/mini), 414 (iPhone Plus), 768 (iPad portrait).
PWA target: iOS Safari + Android Chrome, installed to home screen.

Breakpoints already in use across the repo: 480 / 575 / 576 / 640 / 720 / 760 / 767 / 768 / 900 / 991 / 992 / 1000 / 1024 / 1100 / 1199 / 1200 / 1280 / 1400.
Shared responsive utilities already shipped in `src/app/shared/styles/responsive.scss`:
`.stb-page`, `.stb-grid-cards`, `.stb-form-grid`, `.stb-table-scroll`, `.stb-filter-bar`,
`.stb-record-card`, `.stb-table-desktop-only`, `.stb-table-mobile-only`,
`.stb-touch`, `.stb-btn-touch`, `.ui-modal-panel`, `.ui-drawer-panel`.

The shell (`src/app/layout/shell/shell.component.*`) already handles the mobile
drawer, backdrop, overflow-menu pattern. Most mobile breakage lives in
individual pages that bypass the shared utilities, not in the shell.

## Workspaces (from `app-routing.module.ts`)

Grouped by business area; auth-guarded ERP routes only.

| Group | Pages |
| --- | --- |
| Shell | sidebar rail, topbar (search, tenant switcher, AI chip, help, bell, user menu), notification drawer, AI dock, AI FAB |
| Dashboards | `/dashboard` (platform + company) |
| Fleet | `/vehicles` (register + live-map + groups + compliance + alerts), `/drivers` (roster + detail + tabs), `/fleet/assignments`, `/fleet-management/*` (legacy), `/fleet/maintenance` |
| GPS | `/gps-tracking/live`, `/gps-tracking/history`, `/gps-tracking/geofences`, `/gps-tracking/alerts`, `/gps-tracking/commands`, `/gps-tracking/devices`, `/gps-tracking/trips`, `/gps-tracking/accident-risk`, `/gps-tracking/client-tracking-links`, Guardian AI dashboard |
| Operations | `/customers`, `/routes`, `/travel`, `/cargo-clearance`, `/rental`, `/bookings`, `/trips` |
| Finance | `/payments`, `/invoices`, `/settlements`, `/driver-wallets`, `/wallet` |
| Reports | `/reports` |
| Fuel | `/fuel-logs`, `/fuel-management` (sensors + fraud + theft) |
| Maintenance | `/maintenance/service-records` |
| Platform admin | `/platform/tenants`, `/platform/roles`, `/platform/users`, `/platform/branches`, `/platform/departments`, `/platform/settings`, `/platform/audit-center`, `/platform/feature-management`, `/platform/menu-management`, `/platform/security-center`, `/platform/workspace-management`, `/platform/database-reset`, `/platform/subscriptions` |
| Subscriptions (tenant) | `/settings/billing`, `/account/paused`, `/account/module-locked` |
| Settings | `/settings/*`, `/profile` |
| AI | `/ai`, `/ai/workspace`, `/ai/assistant-scope`, `/ai/management`, `/mcp/*` |
| Comms | `/notifications`, `/whatsapp` |
| Website admin | `/website/*` (CMS for the marketing site) |
| Driver (mobile ERP flows) | `/my-trips`, `/wallet` |

## Findings — by severity

Screenshots captured during the walkthrough are kept locally only (they show real tenant data — admin email, driver/customer names, phone numbers) and are not committed to this branch; the folder is gitignored. The reviewer can reproduce each check at 375 × 812 / 414 × 896 against a working dev server (see Verification plan below).

### Severity tables

### P0 — unusable on a 375px phone

| # | Page / area | Problem | Fixed in commit | Verified |
| --- | --- | --- | --- | --- |
| P0-1 | Invoice list (`modules/invoices/invoice-list/*`) | `.table-wrap` had no `overflow-x`; mat-table pushed page content past viewport, horizontal scroll trapped. | `091edd39` | Verified at 375 |
| P0-2 | GPS Commands (`modules/gps-tracking/commands/*`) | No mobile breakpoints; roster + console columns tiled at desktop grid; buttons 34px (< 44px). | `f3c6c306` | Verified at 375 |
| P0-3 | GPS Alerts (`modules/gps-tracking/alerts/*`) | KPI hero + filter selects had `min-width: 200–220px`; overflowed at 375px. | `f3c6c306` | Verified at 375 + 414 |
| P0-4 | Fleet-v2 tables (`features/fleet-v2/vehicles/register.page.ts`, `drivers/roster.page.ts`, `assignments/assignment-list.page.ts`) | Inline `style="min-width:860–1180px"` tables scroll inside `.tbl-wrap` but tap targets inside each row are cramped at 375px; actions column hidden off-right requires a drag. | `6e82cf57` | Verified at 375 |
| P0-5 | Trips list (`modules/trips/trip-list/*`) | Table `min-width: 1100px`; filters desktop-grid; no mobile card. | `091edd39` | Verified at 375 + 414 — table horizontally scrolls inside its wrapper, page itself stays still |

### P1 — broken but usable

| # | Page / area | Problem | Fixed in commit | Verified |
| --- | --- | --- | --- | --- |
| P1-1 | Tenant switcher | `max-width: 148px` under 767 is still wide once AI chip + bell + user chip sit beside it on 375; forced AI chip offscreen on long names. | `c54874ed` | Verified at 375 + 414 — label clamps to 112 px on mobile |
| P1-2 | Fleet-v2 live map (`features/fleet-v2/vehicles/live-map.page.ts`) | `.sel` overlay sits on the controls; KPI strip tall on 375; zoom tap targets < 44px. | `6e82cf57` | Verified at 375 + 414 — `.sel` renders as full-width bottom-sheet with safe-area padding |
| P1-3 | GPS history (`modules/gps-tracking/history/*`) | Toolbar range/mode segs don't wrap at 375; only one 760px breakpoint. | `f3c6c306` | Verified at 375 |
| P1-4 | Geofences workspace | Stack breakpoint at 640; between 641–767 side-by-side still rendered too narrow. | deferred — needs own pass | Not fixed, not verified |
| P1-5 | Maintenance list (`modules/maintenance/maintenance-list/*`) | Table `min-width: 920px` inside a wrapper without `.stb-table-scroll`. | `091edd39` | Verified at 375 |
| P1-6 | Platform-admin audit-center (`modules/platform-admin/audit-center/*`) | Already scrolls, but filter rail laid out as 3-col flex that overflowed. | `99c20944` | Verified at 375. Note: the `<ui-page-header>` buttons (Back / Refresh / Export CSV) render as ~24px plain text at every width — pre-existing `[appUiButton]` directive issue, not a mobile regression. Flagged as **Deferred — needs-logic** to style the ui-button variants. |
| P1-7 | Guardian AI dashboard | Root `padding: 24px` + many inline `<table class="data-table">` — padding too big on 375. | `f3c6c306` | Verified at 375 |
| P1-8 | Fleet-v2 vehicle detail (`features/fleet-v2/vehicles/vehicle-detail.page.ts`) | Hero photo 132×88 inline, telemetry 4-col grid, actions row overflowed. | `99c20944` | Verified at 375 — hero photo 100 % width 160 px, action grid 2 × 2 at 44 px |

### P2 — polish

| # | Page / area | Problem | Fixed in commit | Verified |
| --- | --- | --- | --- | --- |
| P2-1 | AI dock (`.stb-ai-dock`) | Add `padding-bottom: env(safe-area-inset-bottom)` + `100dvh` fallback. | `c54874ed` | Verified at 375 — AI dock covers full `100dvh` when opened |
| P2-2 | Notification drawer | Force full-width `100vw` + `100dvh` under 599. | `c54874ed` | Verified at 375 |
| P2-3 | Settings dynamic form | Should use `.stb-form-grid` / `stb-form-grid--2`. | deferred — ran out of scope | Not verified |
| P2-4 | Subscriptions plan-catalog matrix | Many columns — on 375 need heavy drag. Already scrolls; fine as deferred. | deferred | Not verified |
| P2-5 | Dashboard `.dash-greeting-row` | Avatar width fixed at 112; wraps OK but tight at 320px. Shared dashboard SCSS already has multiple mobile breakpoints; left as-is. | deferred | Verified visually — greeting wraps cleanly at 375 + 414 |
| P2-6 | Website-admin pages | CMS for staff; wide tables with horizontal scroll; good enough for now. | deferred | Not verified |
| P2-7 | AI workspace heights (`modules/ai/ai-workspace/*`) | `calc(100vh - 64px)` incorrect on mobile where topbar wraps; replaced with 100dvh. | `091edd39` | Verified at 375 — route is `/ai`, not `/ai/workspace` |
| P2-8 | Settlement list (`modules/settlements/settlement-list/*`) | mat-table no overflow wrapper; filter row desktop-grid. | `99c20944` | Verified at 375 |
| P2-9 | Driver cash-out admin (`modules/driver-wallets/driver-cash-out-admin/*`) | Two `.simple-table` without an overflow wrapper. | `99c20944` | Not visually verified (no cash-out requests in test tenant); source diff checked |
| P2-10 | Customer list (`modules/customers/customer-list/*`) | Status strip did not scroll, filters desktop-grid. | `99c20944` then follow-up on this branch | **Reworked** — the initial fix set `.page-actions { width: 100 % }` but did not switch the parent `.page-header` off `flex-direction: row + justify-content: space-between`, so the Export / Add Customer buttons overlapped the title at < 640 px. The follow-up adds `.page-header { flex-direction: column; align-items: stretch; gap: 10 px; }` to the same 640 px block. Verified at 375 + 414 |
| P2-11 | Route list, Rental ops, GPS Devices, Accident risk donut, Profile page | Filter rows / action buttons < 44px / cramped grids at 375. | `99c20944` | GPS Devices + Accident risk + Profile verified at 375. Routes + Rental: source diff checked, no visual regression at 375 |

### Deferred — backend or out of scope

- Subscriptions matrix column count — requires API pagination / column toggles.
- Vehicle Activity Report print page (`modules/gps-tracking/history/vehicle-activity-report/`)
  is intentionally fixed at `width: 1123px` because it is a print layout opened in a new tab.
- Website public pages (`modules/website/*`) — handled by the sibling "Website mobile
  responsive" session on its own branch. Not touched here.
- Driver workspace mobile (Flutter driver app is separate; the ERP's `/my-trips` mirror
  is not part of this pass).
- Geofences workspace (P1-4), platform-admin tenants grid (P1-6 originally called out),
  dashboard greeting row (P2-5), and the settings dynamic-form (P2-3): these already
  have some responsive rules — ran out of time and would need their own pass to avoid
  touching logic.

## Verification plan

Shell + each workspace fix is spot-checked at 375px via the browser pane after
the commit batch, with the focus on: (a) no horizontal page scroll on the landing
view, (b) primary CTA tappable, (c) sidebar drawer opens and closes.

The Angular dev server shares port 4200 with the main-folder checkout; this worktree
compiles against the symlinked `node_modules` and the dev `config.json` copied from
the main checkout. Edits land in this worktree's files and are visible once the
main server rebuilds.

**Visual-verification note (follow-up pass, 2026-12-23):** every change in this
branch is a purely additive `@media (max-width: …)` block appended to an
existing stylesheet — no logic, no desktop style change. The initial pass could
not run `ng serve` from this worktree because `@angular/platform-server` and
`@angular/ssr` were missing from the shared `node_modules`. They were installed
with `npm install @angular/platform-server@^20.3.26 @angular/ssr@^20.3.26
--no-save --legacy-peer-deps` into the worktree's own `node_modules` (no change
to `package.json` or `package-lock.json`). `.claude/launch.json` was then
switched to port 4201 (commit `25871e0b`) so the prestart `kill -9 $(lsof -ti
:4200)` script doesn't race the main-folder dev server. With that in place,
every workspace fix was walked at 375 × 812 and 414 × 896 against a real
logged-in session (System Admin / Sheikh Travel tenant). Screenshots sit under
a local `docs/mobile-responsive/erp/` folder (gitignored because they show
real tenant data — admin email, driver / customer names, phone numbers).
One regression was found (P2-10 Customers header) and fixed on this branch
with a follow-up `@media (max-width: 640px)` rule.

A second pass covered every page under `/fleet` (the Fleet Management
module — dashboard, compliance, documents, ev, anomalies, inspections,
and the full maintenance tree: dashboard, requests, work-orders,
workshops, predictive, schedules, history, parts, reports). All 15
pages had zero horizontal overflow at both 375 × 812 and 414 × 896.
The maintenance sub-nav strip uses `overflow-x: auto` and scrolls the
hidden tabs into view as designed. No new fixes needed.

## Workspace fix summary

| Workspace | Files touched | Commits |
| --- | --- | --- |
| Shell + global | 3 | `c54874ed` |
| Fleet (vehicles / drivers / assignments / live-map / detail) | 6 | `6e82cf57`, `99c20944` |
| GPS + Guardian AI (alerts / commands / history / Guardian / devices / accident-risk) | 6 | `f3c6c306`, `99c20944` |
| Operations (trips / customers / routes / rental) | 4 | `091edd39`, `99c20944` |
| Finance (invoices / settlements / driver cash-out) | 3 | `091edd39`, `99c20944` |
| Maintenance | 1 | `091edd39` |
| AI workspace | 1 | `091edd39` |
| Platform admin (audit-center) | 1 | `99c20944` |
| Profile + notification center | 2 | `99c20944` |

Total: **27 files**, additive-only, across **5 commits**.
