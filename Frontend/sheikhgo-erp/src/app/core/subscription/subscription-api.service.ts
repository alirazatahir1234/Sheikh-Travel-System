import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  ActivityEntry, BillingPage, DeviceLicencesPage, EntitlementsPage, InvoiceDocument, LifecycleRunStats,
  MigrationReviewRow, MyEntitlements, MySubscription, OverrideKind, PlanCatalog, PlanVertical, PlanVersionDraft,
  PlanVersionEditor, PublishApplyMode, SubscriptionActionBody, SubscriptionActionResult,
  SubscriptionBillingCycle, SubscriptionsPage, TenantSubscription
} from './subscription.models';

/** Lifecycle actions by their route segment under `/platform/subscriptions/{tenantId}/`. */
export type SubscriptionActionRoute =
  | 'start-trial' | 'activate' | 'suspend' | 'reactivate' | 'extend' | 'change-plan'
  | 'cancel' | 'undo-cancel' | 'auto-renew' | 'terminate' | 'terminate/reject'
  | 'paid-modules/add' | 'paid-modules/end';

/** The actions the API can preview (`…/preview` stores nothing). */
export const PREVIEWABLE_ACTIONS: readonly SubscriptionActionRoute[] =
  ['activate', 'suspend', 'reactivate', 'extend', 'change-plan', 'cancel', 'terminate'];

export interface RecordPaymentRequest {
  amount: number;
  currencyCode: string;
  receivedOn: string;
  method: string;
  reference: string;
  reason: string;
  emailReceipt: boolean;
  proof: File;
  /** One key per dialog: a repeated click or retry records the payment once. */
  idempotencyKey: string;
}

/** Every HTTP call of Subscription Management. The tenant comes from the route (platform) or the token (me). */
@Injectable({ providedIn: 'root' })
export class SubscriptionApiService {
  private readonly http = inject(HttpClient);
  private readonly subscriptions = `${environment.apiUrl}/platform/subscriptions`;
  private readonly plans = `${environment.apiUrl}/platform/plans`;
  private readonly me = `${environment.apiUrl}/me`;

  // ── Platform: overview ──────────────────────────────────────────────────────────────────

  getPage(filter: { status?: string; plan?: string; q?: string; filter?: string } = {}): Observable<SubscriptionsPage> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(filter)) {
      if (value) params = params.set(key, value);
    }
    return this.http.get<SubscriptionsPage>(this.subscriptions, { params });
  }

  getMigrationReview(): Observable<MigrationReviewRow[]> {
    return this.http.get<MigrationReviewRow[]>(`${this.subscriptions}/migration-review`);
  }

  runLifecycle(): Observable<LifecycleRunStats> {
    return this.http.post<LifecycleRunStats>(`${this.subscriptions}/lifecycle/run`, {});
  }

  closeChangeRequest(requestId: number, done: boolean, note: string): Observable<boolean> {
    return this.http.post<boolean>(`${this.subscriptions}/change-requests/${requestId}/close`, { done, note });
  }

  // ── Platform: one company ───────────────────────────────────────────────────────────────

  getTenant(tenantId: number): Observable<TenantSubscription> {
    return this.http.get<TenantSubscription>(`${this.subscriptions}/${tenantId}`);
  }

  getEntitlements(tenantId: number): Observable<EntitlementsPage> {
    return this.http.get<EntitlementsPage>(`${this.subscriptions}/${tenantId}/entitlements`);
  }

  getDevices(tenantId: number): Observable<DeviceLicencesPage> {
    return this.http.get<DeviceLicencesPage>(`${this.subscriptions}/${tenantId}/devices`);
  }

  getBilling(tenantId: number): Observable<BillingPage> {
    return this.http.get<BillingPage>(`${this.subscriptions}/${tenantId}/billing`);
  }

  getActivity(tenantId: number, type?: string, take = 100): Observable<ActivityEntry[]> {
    let params = new HttpParams().set('take', take);
    if (type) params = params.set('type', type);
    return this.http.get<ActivityEntry[]>(`${this.subscriptions}/${tenantId}/activity`, { params });
  }

  getInvoice(tenantId: number, invoiceId: number): Observable<InvoiceDocument> {
    return this.http.get<InvoiceDocument>(`${this.subscriptions}/${tenantId}/invoices/${invoiceId}`);
  }

  // ── Platform: lifecycle actions ─────────────────────────────────────────────────────────

  act(tenantId: number, action: SubscriptionActionRoute, body: SubscriptionActionBody): Observable<SubscriptionActionResult> {
    return this.http.post<SubscriptionActionResult>(`${this.subscriptions}/${tenantId}/${action}`, body);
  }

  preview(tenantId: number, action: SubscriptionActionRoute, body: SubscriptionActionBody): Observable<SubscriptionActionResult> {
    return this.http.post<SubscriptionActionResult>(`${this.subscriptions}/${tenantId}/${action}/preview`, body);
  }

  // ── Platform: overrides ─────────────────────────────────────────────────────────────────

  addOverride(
    tenantId: number,
    body: { kind: OverrideKind; key: string; value?: number | null; expiresOn?: string | null; reason: string }
  ): Observable<number> {
    return this.http.post<number>(`${this.subscriptions}/${tenantId}/overrides`, body);
  }

  updateOverride(
    tenantId: number, overrideId: number, update: 'approve' | 'reject' | 'remove' | 'expiry',
    body: { reason: string; expiresOn?: string | null }
  ): Observable<boolean> {
    return this.http.post<boolean>(`${this.subscriptions}/${tenantId}/overrides/${overrideId}/${update}`, body);
  }

  // ── Platform: invoices and payments ─────────────────────────────────────────────────────

  createInvoice(
    tenantId: number,
    body: { description: string; amount: number; dueOn?: string | null; periodStart?: string | null; periodEnd?: string | null; reason: string }
  ): Observable<string> {
    return this.http.post<string>(`${this.subscriptions}/${tenantId}/invoices`, body);
  }

  previewPayment(tenantId: number, invoiceId: number, amount: number, currencyCode: string): Observable<SubscriptionActionResult> {
    return this.http.post<SubscriptionActionResult>(
      `${this.subscriptions}/${tenantId}/invoices/${invoiceId}/payments/preview`, { amount, currencyCode });
  }

  recordPayment(tenantId: number, invoiceId: number, request: RecordPaymentRequest): Observable<SubscriptionActionResult> {
    const form = new FormData();
    form.set('Amount', String(request.amount));
    form.set('CurrencyCode', request.currencyCode);
    form.set('ReceivedOn', request.receivedOn);
    form.set('Method', request.method);
    form.set('Reference', request.reference);
    form.set('Reason', request.reason);
    form.set('EmailReceipt', String(request.emailReceipt));
    form.set('Proof', request.proof, request.proof.name);
    return this.http.post<SubscriptionActionResult>(
      `${this.subscriptions}/${tenantId}/invoices/${invoiceId}/payments`, form,
      { headers: { 'Idempotency-Key': request.idempotencyKey } });
  }

  voidInvoice(tenantId: number, invoiceId: number, reason: string): Observable<string> {
    return this.http.post<string>(`${this.subscriptions}/${tenantId}/invoices/${invoiceId}/void`, { reason });
  }

  issueCreditNote(tenantId: number, invoiceId: number, amount: number, reason: string): Observable<string> {
    return this.http.post<string>(`${this.subscriptions}/${tenantId}/invoices/${invoiceId}/credit-notes`, { amount, reason });
  }

  sendInvoice(tenantId: number, invoiceId: number): Observable<boolean> {
    return this.http.post<boolean>(`${this.subscriptions}/${tenantId}/invoices/${invoiceId}/send`, {});
  }

  sendReminder(tenantId: number): Observable<boolean> {
    return this.http.post<boolean>(`${this.subscriptions}/${tenantId}/reminder`, {});
  }

  getProof(tenantId: number, paymentId: number): Observable<{ url: string; fileName?: string | null }> {
    return this.http.get<{ url: string; fileName?: string | null }>(`${this.subscriptions}/${tenantId}/payments/${paymentId}/proof`);
  }

  // ── Platform: device licences ───────────────────────────────────────────────────────────

  changeLicence(
    tenantId: number, licenceId: number, action: 'activate' | 'suspend' | 'deactivate',
    body: { reason: string; note?: string | null; stopBilling?: boolean; resumeOn?: string | null }
  ): Observable<boolean> {
    return this.http.post<boolean>(`${this.subscriptions}/${tenantId}/devices/${licenceId}/${action}`, body);
  }

  // ── Platform: plans ─────────────────────────────────────────────────────────────────────

  getCatalog(): Observable<PlanCatalog> {
    return this.http.get<PlanCatalog>(this.plans);
  }

  getPlanVerticals(): Observable<PlanVertical[]> {
    return this.http.get<PlanVertical[]>(`${this.plans}/verticals`);
  }

  getPlanVersion(planVersionId: number): Observable<PlanVersionEditor> {
    return this.http.get<PlanVersionEditor>(`${this.plans}/versions/${planVersionId}`);
  }

  /** Creates a plan with its first draft; answers the draft's id. */
  createPlan(planCode: string, planName: string, planDescription: string | null, draft: PlanVersionDraft): Observable<number> {
    return this.http.post<number>(this.plans, { planCode, planName, planDescription, draft });
  }

  /** Starts a draft from the plan's published version; answers the draft's id. */
  createDraft(planCode: string): Observable<number> {
    return this.http.post<number>(`${this.plans}/${encodeURIComponent(planCode)}/versions`, {});
  }

  saveDraft(planVersionId: number, draft: PlanVersionDraft): Observable<number> {
    return this.http.put<number>(`${this.plans}/versions/${planVersionId}`, draft);
  }

  deleteDraft(planVersionId: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.plans}/versions/${planVersionId}`);
  }

  publish(planVersionId: number, applyMode: PublishApplyMode, reason: string): Observable<unknown> {
    return this.http.post<unknown>(`${this.plans}/versions/${planVersionId}/publish`, { applyMode, reason });
  }

  /** Brings an archived plan back and publishes its last published version again (SG-47). */
  restorePlan(planCode: string, reason?: string): Observable<boolean> {
    return this.http.post<boolean>(`${this.plans}/${encodeURIComponent(planCode)}/restore`, { reason: reason ?? null });
  }

  archivePlan(planCode: string, reason?: string): Observable<boolean> {
    return this.http.post<boolean>(`${this.plans}/${encodeURIComponent(planCode)}/archive`, { reason: reason ?? null });
  }

  // ── The signed-in user's own company ────────────────────────────────────────────────────

  getMyEntitlements(): Observable<MyEntitlements> {
    return this.http.get<MyEntitlements>(`${this.me}/entitlements`);
  }

  getMySubscription(): Observable<MySubscription> {
    return this.http.get<MySubscription>(`${this.me}/subscription`);
  }

  getMyInvoice(invoiceId: number): Observable<InvoiceDocument> {
    return this.http.get<InvoiceDocument>(`${this.me}/invoices/${invoiceId}`);
  }

  requestChange(body: { planCode?: string | null; units?: number | null; billingCycle?: SubscriptionBillingCycle | null; note: string }): Observable<boolean> {
    return this.http.post<boolean>(`${this.me}/subscription/change-request`, body);
  }

  cancelAtPeriodEnd(note: string): Observable<boolean> {
    return this.http.post<boolean>(`${this.me}/subscription/cancel`, { note });
  }

  undoCancel(): Observable<boolean> {
    return this.http.post<boolean>(`${this.me}/subscription/undo-cancel`, {});
  }
}
