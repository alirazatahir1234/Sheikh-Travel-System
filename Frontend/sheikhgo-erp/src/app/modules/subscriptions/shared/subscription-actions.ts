import { SUBSCRIPTION_PERMISSIONS } from '../../../core/subscription/subscription.models';
import { SubscriptionDialogKind } from '../dialogs/subscription-action-dialog.component';

/** What an action code from the API opens, what its button says and which permission it needs. */
export interface ActionSpec {
  code: string;
  label: string;
  /** A lifecycle dialog, the payment dialog, or a direct call. */
  opens: SubscriptionDialogKind | 'RecordPayment' | 'SendReminder' | 'Review';
  permission: string;
}

const P = SUBSCRIPTION_PERMISSIONS;

const SPECS: Record<string, ActionSpec> = {
  RecordPayment: { code: 'RecordPayment', label: 'Record payment', opens: 'RecordPayment', permission: P.recordPayment },
  Remind: { code: 'Remind', label: 'Remind', opens: 'SendReminder', permission: P.view },
  SendReminder: { code: 'SendReminder', label: 'Send reminder', opens: 'SendReminder', permission: P.view },
  Extend: { code: 'Extend', label: 'Extend / grace', opens: 'Extend', permission: P.extend },
  ExtendTrial: { code: 'ExtendTrial', label: 'Extend trial', opens: 'Extend', permission: P.extend },
  ChangePlan: { code: 'ChangePlan', label: 'Change plan', opens: 'ChangePlan', permission: P.changePlan },
  Convert: { code: 'Convert', label: 'Convert', opens: 'Activate', permission: P.suspend },
  Activate: { code: 'Activate', label: 'Activate', opens: 'Activate', permission: P.suspend },
  Renew: { code: 'Renew', label: 'Renew', opens: 'Activate', permission: P.suspend },
  StartTrial: { code: 'StartTrial', label: 'Start trial', opens: 'StartTrial', permission: P.suspend },
  Suspend: { code: 'Suspend', label: 'Suspend', opens: 'Suspend', permission: P.suspend },
  Reactivate: { code: 'Reactivate', label: 'Reactivate', opens: 'Reactivate', permission: P.suspend },
  Cancel: { code: 'Cancel', label: 'Cancel at period end', opens: 'Cancel', permission: P.changePlan },
  UndoCancel: { code: 'UndoCancel', label: 'Undo cancel', opens: 'UndoCancel', permission: P.changePlan },
  Terminate: { code: 'Terminate', label: 'Terminate', opens: 'Terminate', permission: P.terminate },
  Review: { code: 'Review', label: 'Review', opens: 'Review', permission: P.view }
};

export function actionSpec(code: string | null | undefined): ActionSpec | null {
  return code ? SPECS[code] ?? null : null;
}

/** The specs of the codes the user may use, in the API's order (the first is the primary button). */
export function allowedActions(codes: readonly string[] | null | undefined, hasPermission: (code: string) => boolean): ActionSpec[] {
  return (codes ?? [])
    .map(code => SPECS[code])
    .filter((spec): spec is ActionSpec => !!spec && hasPermission(spec.permission));
}

/** Rows of a table as CSV text (RFC 4180 quoting; formulas are neutralised for spreadsheets). */
export function toCsv(header: readonly string[], rows: readonly (string | number | null | undefined)[][]): string {
  const cell = (value: string | number | null | undefined): string => {
    let text = value === null || value === undefined ? '' : String(value);
    if (/^[=+\-@\t\r]/.test(text) && typeof value !== 'number') text = `'${text}`;
    return /[",\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
  };
  return [header, ...rows].map(row => row.map(cell).join(',')).join('\r\n');
}

export function downloadText(fileName: string, text: string, type = 'text/csv;charset=utf-8'): void {
  const url = URL.createObjectURL(new Blob(['﻿', text], { type }));
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  URL.revokeObjectURL(url);
}
