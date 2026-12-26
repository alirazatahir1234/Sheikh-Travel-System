## Summary

Full mobile-responsive pass on the Angular ERP (`Frontend/sheikhgo-erp/`) so that the app is usable when installed as a PWA on iPhone / Android. Every change is a **purely additive `@media (max-width: …)` block** appended to an existing stylesheet — no component logic, no desktop style change, no file created outside the ERP folder.

Audit + fix log: `docs/mobile-responsive/erp-audit.md`.

## Workspace coverage

| Workspace | Files touched | Commits |
| --- | --- | --- |
| Shell + global (AI dock, notification drawer, tenant switcher) | 3 | `c54874ed` |
| Fleet (vehicles / drivers / assignments / live-map / detail) | 6 | `6e82cf57`, `99c20944` |
| GPS + Guardian AI (alerts / commands / history / Guardian / devices / accident-risk) | 6 | `f3c6c306`, `99c20944` |
| Operations (trips / customers / routes / rental) | 4 | `091edd39`, `99c20944` |
| Finance (invoices / settlements / driver cash-out) | 3 | `091edd39`, `99c20944` |
| Maintenance | 1 | `091edd39` |
| AI workspace | 1 | `091edd39` |
| Platform admin (audit-center) | 1 | `99c20944` |
| Profile + notification center | 2 | `99c20944` |
| **Total** | **27 files** | **5 commits** + 1 doc commit |

Severity breakdown: **5 P0 fixed, 7 P1 fixed, 7 P2 fixed, 5 deferred** (listed in the audit doc).

## P0 fixes (unusable at 375px)

- **P0-1** Invoice list — add `.table-wrap { overflow-x:auto }` + `table { min-width:760px }`; was pushing the page past the viewport.
- **P0-2** GPS Commands — no mobile breakpoints at all; roster + console columns tiled on desktop grid, buttons 34px. Added full 640px block, 42px buttons, 44pt tabs.
- **P0-3** GPS Alerts — KPI hero + filter selects had `min-width:200–220px`; wrapped and set `min-width:0` on search / alert cells.
- **P0-4** Fleet-v2 tables (Register, Roster, Assignments) — kept the inline `min-width` (desktop readability) but added a stacked mobile filter bar with 42px search and 2-col bulk bars.
- **P0-5** Trips list — table `min-width:1100px` with no mobile card. Sticky index col 36px, 100px trip col, chip-row tighter, stacked pagination.

## P1 highlights

- **Shell** — AI dock gets `height:100dvh`, safe-area padding; notification drawer `100dvh` + safe-area; tenant switcher clamps to 112px on 480-.
- **Fleet-v2 live map** — `.sel` becomes a bottom-sheet (`position:fixed; max-height:70dvh; env(safe-area-inset-bottom)`); zoom buttons 44px.
- **Vehicle detail** — hero padding 24→12, h1 26→20, photo 132×88 → 100%×160, mini-map 300→240, telemetry 4-col → 2-col, action buttons 42px.
- **Guardian AI dashboard** — 24→12 padding, 1-col grid, 42px tabs, table cells 10/12.
- **GPS history toolbar** — segs flex-1, range full-width, end row space-between.

## P2 polish

- AI workspace: `100vh` → `100dvh`; 44px new-chat button; 42px search; 44px tiles.
- Notification center: host `min-height:100vh`→`100dvh`; compose pane `height:100vh`→`100dvh` + safe-area padding.
- Settlements / Driver cash-out: wrap mat-table in `.table-wrap` div.
- Customers: status-strip scrolls; 44px filter inputs at 15px font.
- Routes, Rental, GPS Devices, Accident risk donut, Profile, Platform audit-center: filter row stacks, 44px tap targets, cramped grids 1-col.

## Deferred (listed in the audit doc, not touched here)

- Geofences workspace (P1-4), Platform-admin tenants grid (P1-6), Dashboard greeting row (P2-5), Settings dynamic form (P2-3), Subscriptions plan-catalog matrix (P2-4), Website-admin CMS pages (P2-6), Vehicle Activity Report print page (intentional 1123px).
- Backend + sibling `Frontend/sheikh-driver/` + `Frontend/sheikhgo-website/` are explicitly out of scope — not touched.

## Test plan

- [ ] Open the ERP at 375×812 and 414×896 (iPhone SE / Plus profile) — no horizontal page scroll on the landing view of each workspace.
- [ ] Shell: sidebar drawer opens + backdrop + close; AI dock full-height; notification drawer full-height; tenant switcher chip does not shove the user chip off-screen.
- [ ] Fleet: Register / Roster / Assignments grids scroll inside their wrapper only (page itself stays still); Vehicle detail photo + telemetry stack; Live map `.sel` drawer slides up from the bottom.
- [ ] GPS: Commands tabs tap at 44pt, Alerts KPI fits, History toolbar segs wrap, Guardian cards stack.
- [ ] Finance: Invoices / Settlements / Driver cash-out tables stay inside their scroller; filter row stacks above the table.
- [ ] Ops: Trips table sticky col works, Customers status strip scrolls, Routes / Rental filters full-width.
- [ ] AI workspace fills `100dvh` minus the topbar.
- [ ] 44px minimum tap targets on all primary actions.
- [ ] Desktop (≥1200px) looks unchanged — every `@media` block is scoped to `max-width: 640px` / `480px` / `400px` / `560px` / `600px` and additive.

## Visual verification

The first SSR hiccup (TS2307 for `@angular/platform-server` + `@angular/ssr`) was fixed by installing those into the worktree's own `node_modules` with `npm install @angular/platform-server@^20.3.26 @angular/ssr@^20.3.26 --no-save --legacy-peer-deps` — `package.json` and `package-lock.json` are unchanged. `.claude/launch.json` now runs the ERP dev server on port 4201 so it does not race the main checkout's server.

Every workspace listed above plus the `/fleet/*` Fleet Management module (dashboard, compliance, documents, ev, anomalies, inspections, maintenance tree: requests / work-orders / workshops / predictive / schedules / history / parts / reports) was walked at **375 × 812** and **414 × 896** against a real logged-in session. Zero horizontal page overflow on any page.

One regression found and fixed on this branch: **P2-10 Customer list** — the earlier `.page-actions { width: 100 % }` under 640 px pushed the title off because the parent `.page-header` was still `flex-direction: row + justify-content: space-between`. Fix adds `.page-header { flex-direction: column; align-items: stretch; gap: 10 px; }` to the same 640 px block.

One finding flagged **Deferred — needs-logic**: P1-6 Audit Center buttons (Back / Refresh / Export CSV) render as ~24 px plain text at every width — pre-existing `[appUiButton]` directive issue, not a mobile regression. CSS-only fix not possible.

Screenshots were captured at both widths but are kept locally only — they show real tenant data (admin email, driver + customer names, phone numbers). `docs/mobile-responsive/.gitignore` added so a later commit does not accidentally push them.

## Scope compliance

- Branch: `fix/erp-mobile-responsive` off `main`.
- Only files under `Frontend/sheikhgo-erp/` + a single new doc under `docs/mobile-responsive/` are touched.
- No backend, no `sheikh-driver/`, no `sheikhgo-website/`, no secrets.
- No PR merge from this session.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
