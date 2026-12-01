import { Component, DestroyRef, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Subject, of } from 'rxjs';
import { catchError, debounceTime, map, switchMap, tap } from 'rxjs/operators';
import {
  ConsequencePreview, ExtensionType, PlanVersion, SubscriptionActionBody, SubscriptionActionResult,
  SubscriptionBillingCycle, TenantSubscription
} from '../../../core/subscription/subscription.models';
import { PREVIEWABLE_ACTIONS, SubscriptionActionRoute, SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { addDays, formatDay, formatMoney, subscriptionErrorMessage } from '../../../core/subscription/subscription.util';
import { ActionDialogComponent } from '../shared/action-dialog.component';

export type SubscriptionDialogKind =
  | 'StartTrial' | 'Activate' | 'Suspend' | 'Reactivate' | 'Extend' | 'ChangePlan'
  | 'Cancel' | 'UndoCancel' | 'Terminate' | 'RejectTermination';

const ROUTE: Record<SubscriptionDialogKind, SubscriptionActionRoute> = {
  StartTrial: 'start-trial',
  Activate: 'activate',
  Suspend: 'suspend',
  Reactivate: 'reactivate',
  Extend: 'extend',
  ChangePlan: 'change-plan',
  Cancel: 'cancel',
  UndoCancel: 'undo-cancel',
  Terminate: 'terminate',
  RejectTermination: 'terminate/reject'
};

const TITLE: Record<SubscriptionDialogKind, string> = {
  StartTrial: 'Start trial',
  Activate: 'Activate subscription',
  Suspend: 'Suspend subscription',
  Reactivate: 'Reactivate subscription',
  Extend: 'Extend access',
  ChangePlan: 'Change plan',
  Cancel: 'Cancel at period end',
  UndoCancel: 'Undo cancellation',
  Terminate: 'Terminate subscription',
  RejectTermination: 'Reject termination request'
};

const SUSPEND_REASONS = ['Non-payment', 'Customer request', 'Fraud or abuse', 'Other'];
const EXTEND_REASONS = ['Customer promised payment', 'Billing dispute', 'Goodwill', 'Other'];

/** Shown instead of asking the API, which refuses a "change" to what is already in use. */
const SAME_PLAN_PREVIEW: ConsequencePreview = {
  title: 'What happens',
  lines: [],
  notes: ['This is the current plan, cycle and unit count. Change one of them to see what happens.']
};

/**
 * Every lifecycle change of S8 in one dialog: the fields the action needs, the API's preview of
 * what will happen, and one button that names the result. The row version the page was loaded
 * with goes back with the write; a stale one is refused (409) rather than overwriting.
 */
@Component({
  selector: 'sgs-subscription-action-dialog',
  standalone: true,
  imports: [FormsModule, ActionDialogComponent],
  templateUrl: './subscription-action-dialog.component.html'
})
export class SubscriptionActionDialogComponent implements OnInit {
  private readonly api = inject(SubscriptionApiService);
  private readonly destroyRef = inject(DestroyRef);

  readonly kind = input.required<SubscriptionDialogKind>();
  readonly tenant = input.required<TenantSubscription>();

  readonly closed = output<void>();
  readonly done = output<SubscriptionActionResult>();

  readonly suspendReasons = SUSPEND_REASONS;
  readonly extendReasons = EXTEND_REASONS;
  readonly cycles = signal<SubscriptionBillingCycle[]>(['Monthly', 'Quarterly', 'Yearly']);

  // Form state.
  reasonChoice = '';
  note = '';
  trialDays: number | null = null;
  effective: 'now' | 'date' = 'now';
  effectiveOn = '';
  keepIngest = true;
  keepIngestDays = 30;
  confirmCode = '';
  extensionType: ExtensionType = 'Grace';
  until = '';
  planVersionId: number | null = null;
  billingCycle: SubscriptionBillingCycle = 'Monthly';
  units = 1;
  immediately = true;

  readonly plans = signal<PlanVersion[]>([]);
  readonly preview = signal<ConsequencePreview | null>(null);
  readonly previewLoading = signal(false);
  readonly previewError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  /** Bumped on every field change so the computed labels re-read the plain form fields. */
  private readonly revision = signal(0);

  private readonly previewRequests = new Subject<SubscriptionActionBody | null>();

  readonly title = computed(() => TITLE[this.kind()]);
  readonly canPreview = computed(() => PREVIEWABLE_ACTIONS.includes(ROUTE[this.kind()]));
  readonly danger = computed(() => this.kind() === 'Suspend' || this.kind() === 'Terminate');
  readonly expectedCode = computed(() => this.tenant().tenantCode?.trim() || String(this.tenant().tenantId));

  readonly context = computed(() => {
    const t = this.tenant();
    const plan = `${t.plan.planName} v${t.plan.planVersion}`;
    switch (this.kind()) {
      case 'Extend':
        return t.balance.oldestOpenInvoiceNumber
          ? `${t.tenantName} · invoice ${t.balance.oldestOpenInvoiceNumber} · ${formatMoney(t.balance.outstanding, t.balance.currencyCode)} open`
          : `${t.tenantName} · ${plan}`;
      case 'ChangePlan':
        return `${t.tenantName} · ${plan} · ${t.plan.billingCycle} · ${t.plan.licensedUnits} units · period `
          + `${formatDay(t.dates.currentPeriodStart)} – ${formatDay(t.dates.currentPeriodEnd)}`;
      default:
        return [t.tenantName, t.tenantCode, plan].filter(Boolean).join(' · ');
    }
  });

  readonly selectedPlan = computed(() => {
    this.revision();
    return this.plans().find(p => p.id === this.planVersionId) ?? null;
  });

  readonly confirmLabel = computed(() => {
    this.revision();
    switch (this.kind()) {
      case 'Suspend': return 'Suspend subscription';
      case 'Extend': return this.until ? `Extend to ${formatDay(this.until)}` : 'Extend';
      case 'ChangePlan': return this.selectedPlan() ? `Change to ${this.selectedPlan()!.planName}` : 'Change plan';
      case 'Terminate': return this.tenant().pendingTermination ? 'Terminate subscription' : 'Request termination';
      case 'Cancel': return 'Cancel at period end';
      case 'UndoCancel': return 'Keep the subscription';
      case 'RejectTermination': return 'Reject request';
      case 'StartTrial': return 'Start trial';
      case 'Activate': return 'Activate';
      case 'Reactivate': return 'Reactivate';
    }
  });

  readonly invalid = computed(() => {
    this.revision();
    return this.validationMessage() !== null;
  });

  ngOnInit(): void {
    const t = this.tenant();
    this.until = addDays(t.dates.today, 7);
    this.effectiveOn = t.dates.today;
    this.billingCycle = t.plan.billingCycle;
    this.units = t.plan.licensedUnits;
    this.planVersionId = t.plan.planVersionId ?? null;

    this.previewRequests.pipe(
      debounceTime(300),
      tap(() => this.previewError.set(null)),
      switchMap(body => {
        if (!body) {
          this.previewLoading.set(false);
          return of(this.samePlan() ? SAME_PLAN_PREVIEW : null);
        }
        // The "same plan" note stops being true the moment a real preview is asked for.
        if (this.preview() === SAME_PLAN_PREVIEW) this.preview.set(null);
        this.previewLoading.set(true);
        return this.api.preview(t.tenantId, ROUTE[this.kind()], body).pipe(
          map(result => result.preview ?? null),
          catchError(err => {
            this.previewError.set(subscriptionErrorMessage(err, 'The preview could not be worked out.'));
            return of(null);
          }),
          tap(() => this.previewLoading.set(false))
        );
      }),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(preview => this.preview.set(preview));

    if (this.kind() === 'ChangePlan') {
      this.api.getCatalog().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: catalog => {
          const published = catalog.plans
            .filter(p => !p.isArchived && !!p.current)
            .map(p => p.current as PlanVersion)
            // Money never changes currency through a plan change.
            .filter(v => v.currencyCode === t.plan.currencyCode || v.id === t.plan.planVersionId);
          this.plans.set(published);
          if (!published.some(p => p.id === this.planVersionId)) {
            this.planVersionId = published[0]?.id ?? null;
          }
          this.onPlanChange();
        },
        error: err => this.error.set(subscriptionErrorMessage(err, 'The plan catalog could not be loaded.'))
      });
    } else {
      this.changed();
    }
  }

  onPlanChange(): void {
    const plan = this.plans().find(p => p.id === this.planVersionId);
    if (plan) {
      const offered: SubscriptionBillingCycle[] = [];
      if (plan.offerMonthly) offered.push('Monthly');
      if (plan.offerQuarterly) offered.push('Quarterly');
      if (plan.offerYearly) offered.push('Yearly');
      this.cycles.set(offered.length ? offered : ['Monthly']);
      if (!this.cycles().includes(this.billingCycle)) this.billingCycle = this.cycles()[0];
      if (this.units < plan.minUnits) this.units = plan.minUnits;
    }
    this.changed();
  }

  /** Any field changed: recompute labels and ask the API what would happen. */
  changed(): void {
    this.revision.update(v => v + 1);
    this.error.set(null);
    if (!this.canPreview()) return;
    this.previewRequests.next(this.previewBody());
  }

  confirm(): void {
    const problem = this.validationMessage();
    if (problem) {
      this.error.set(problem);
      return;
    }
    const t = this.tenant();
    this.busy.set(true);
    this.error.set(null);
    this.api.act(t.tenantId, ROUTE[this.kind()], { ...this.body(), reason: this.reasonText(), rowVersion: t.rowVersion })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: result => {
          this.busy.set(false);
          this.done.emit(result);
        },
        error: err => {
          this.busy.set(false);
          this.error.set(subscriptionErrorMessage(err));
        }
      });
  }

  private reasonText(): string {
    const parts = [this.reasonChoice.trim(), this.note.trim()].filter(Boolean);
    return parts.join(' — ').slice(0, 500);
  }

  /** The action's own fields, without reason and row version. */
  private body(): SubscriptionActionBody {
    switch (this.kind()) {
      case 'StartTrial':
        return this.trialDays ? { trialDays: this.trialDays } : {};
      case 'Suspend':
        return {
          effectiveOn: this.effective === 'date' && this.effectiveOn ? this.effectiveOn : undefined,
          keepIngestDays: this.keepIngest ? this.keepIngestDays : 0,
          confirmCode: this.confirmCode.trim()
        };
      case 'Extend':
        return { extensionType: this.extensionType, until: this.until };
      case 'ChangePlan':
        return {
          planVersionId: this.planVersionId ?? undefined,
          billingCycle: this.billingCycle,
          units: this.units,
          immediately: this.immediately
        };
      case 'Terminate':
        return { confirmCode: this.confirmCode.trim() };
      default:
        return {};
    }
  }

  /** Null when the fields a preview needs are not filled in yet. */
  private previewBody(): SubscriptionActionBody | null {
    switch (this.kind()) {
      case 'Extend':
        return this.until ? this.body() : null;
      case 'ChangePlan':
        return this.planVersionId && this.units > 0 && !this.samePlan() ? this.body() : null;
      case 'Terminate':
        // The API checks the typed code for a preview as well.
        return { confirmCode: this.confirmCode.trim() || this.expectedCode() };
      case 'Suspend':
        return { ...this.body(), confirmCode: undefined };
      default:
        return this.body();
    }
  }

  /**
   * The form holds exactly what the company already has. The API refuses that as a change, unless a
   * scheduled change is waiting: choosing the current plan then replaces it.
   */
  private samePlan(): boolean {
    const t = this.tenant();
    return this.kind() === 'ChangePlan' && !t.pendingChange
      && this.planVersionId === t.plan.planVersionId
      && this.billingCycle === t.plan.billingCycle
      && this.units === t.plan.licensedUnits;
  }

  private validationMessage(): string | null {
    const needsNote = this.kind() === 'Suspend' || this.kind() === 'Extend';
    if (needsNote && !this.reasonChoice) return 'Choose a reason.';
    if (!this.note.trim()) return needsNote ? 'Write a note for the log.' : 'A reason is required.';

    switch (this.kind()) {
      case 'Suspend':
        if (this.effective === 'date' && !this.effectiveOn) return 'Choose the date the suspension starts.';
        if (this.confirmCode.trim().toLowerCase() !== this.expectedCode().toLowerCase()) return `Type ${this.expectedCode()} to confirm.`;
        return null;
      case 'Terminate':
        if (this.confirmCode.trim().toLowerCase() !== this.expectedCode().toLowerCase()) return `Type ${this.expectedCode()} to confirm.`;
        return null;
      case 'Extend':
        return this.until ? null : 'Choose the date to extend to.';
      case 'ChangePlan':
        if (!this.planVersionId) return 'Choose a plan.';
        if (!(this.units > 0)) return 'Units must be at least 1.';
        return this.samePlan() ? 'Choose a different plan, cycle or unit count.' : null;
      case 'StartTrial':
        return this.trialDays !== null && (this.trialDays < 1 || this.trialDays > 365) ? 'Trial days must be between 1 and 365.' : null;
      default:
        return null;
    }
  }

  dayLabel(iso: string): string {
    return formatDay(iso, true);
  }
}
