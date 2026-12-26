/**
 * What the API enforces on a new password (ResetPasswordWithTokenCommand, ChangePasswordCommand):
 *  - never fewer than PASSWORD_MIN_LENGTH_FLOOR characters (the validators' floor);
 *  - the company's `password.min_length` security policy: PASSWORD_DEFAULT_MIN_LENGTH unless
 *    the company changed it;
 *  - upper case, lower case, digit and symbol when the company's `password.complexity` is on;
 *  - different from the current password.
 * A company's own values cannot be read before sign-in (the reset link is anonymous), so the
 * forms state the rule in words; the API's refusal then names the exact number.
 * Backend/SheikhTravelSystem.Tests/Auth/PasswordPolicyHintTests.cs fails if these drift.
 */
export const PASSWORD_MIN_LENGTH_FLOOR = 6;
export const PASSWORD_DEFAULT_MIN_LENGTH = 8;

/** Shown next to every "new password" field before the user submits. */
export const PASSWORD_POLICY_HINTS: readonly string[] = [
  `At least ${PASSWORD_DEFAULT_MIN_LENGTH} characters, unless your company has set a different length `
    + `(never fewer than ${PASSWORD_MIN_LENGTH_FLOOR}).`,
  'Your company may also require an upper-case letter, a lower-case letter, a number and a symbol.',
  'Different from your current password.'
];
