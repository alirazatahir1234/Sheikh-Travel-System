/**
 * Marker for every ERP code path that still needs the backend half of the multi-vertical catalog
 * (Chunk B.3 — `GET /api/platform/subscriptions/verticals`) or the entitlement wiring
 * (Chunk B.4 — vertical-based `RequiredModuleCodes`, per-vertical GPS defaults).
 *
 * Current grep hits (keep this list in sync when adding more):
 *
 * 1. `plan-catalog.page.ts` — the New Plan modal uses `PLAN_VERTICAL_CATALOG` from the client
 *    catalog instead of calling `/verticals`. When B.3 lands, replace the import with a call to
 *    `SubscriptionApiService.getVerticals()` and keep the client constant as a fallback.
 *
 * 2. `plan-catalog.page.ts` → `createPlan()` submission payload — `verticalCode` and
 *    `includedVerticals` are included in the body for forward-compatibility. The backend ignores
 *    them today; it reads `planGroup` to resolve the module set. B.4 flips that around.
 *
 * 3. `plan-editor.page.ts` — the grouped module picker classifies modules via
 *    `classifyModule()` on the client. When the server starts returning `band` and
 *    `owningVerticalCode` in `moduleOptions`, this client classification becomes a fallback.
 *
 * 4. `plan-editor.page.ts` — the forbidden-module warning is an ERP-side guard. B.4 adds the same
 *    check inside `PublishPlanVersionCommand` so a published plan can never violate the vertical's
 *    `RequiredModuleCodes` contract (hand-edited draft or not).
 *
 * 5. Any place that still forces GPS on because `CoreModuleCodes = [GPS]`. Chunk A unlocked the
 *    Assign-Plan screen; B.4 does the same for entitlement / menu / API authorization.
 *
 * Do not delete this marker without taking every `MULTI_VERTICAL_BACKEND_PENDING` comment with
 * it. `grep -rn MULTI_VERTICAL_BACKEND_PENDING src` must come up empty before the feature is
 * considered done.
 */
export const MULTI_VERTICAL_BACKEND_PENDING = true as const;
