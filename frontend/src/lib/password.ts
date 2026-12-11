/** Same as PasswordRules.MaxLength in the API. */
export const MAX_PASSWORD_LENGTH = 128;

// The same five rules as PasswordRules.cs in the API. The API checks them again.
const RULES: { missing: string; test: (password: string) => boolean }[] = [
  { missing: '8 characters', test: (p) => p.length >= 8 },
  { missing: 'a lower-case letter', test: (p) => /\p{Ll}/u.test(p) },
  { missing: 'an upper-case letter', test: (p) => /\p{Lu}/u.test(p) },
  { missing: 'a number', test: (p) => /\p{Nd}/u.test(p) },
  { missing: 'a symbol', test: (p) => /[^\p{L}\p{Nd}]/u.test(p) },
];

export const RULE_COUNT = RULES.length;

const LABELS = ['', 'Weak', 'Weak', 'Fair', 'Good', 'Strong'];

/** How many rules the password meets, in words too, and what it still needs. Only "Strong" is accepted. */
export function passwordStrength(password: string) {
  const missing = RULES.filter((rule) => !rule.test(password)).map((rule) => rule.missing);
  const met = password ? RULE_COUNT - missing.length : 0;
  return { met, label: LABELS[met], missing };
}

/** Same form as PasswordRules.IsUsername in the API, which saves it in lower case. */
export function isUsername(value: string): boolean {
  return /^[a-z0-9][a-z0-9._]{1,28}[a-z0-9]$/.test(value.trim().toLowerCase());
}

const SKIPPED_KEY = 'fletchwise_password_skipped_v1';

/** Whether this user chose "Not now" before, so the question comes only once per browser. */
export function hasSkippedPassword(userId: string): boolean {
  try {
    return window.localStorage.getItem(SKIPPED_KEY) === userId;
  } catch {
    return false;
  }
}

export function skipPassword(userId: string): void {
  try {
    window.localStorage.setItem(SKIPPED_KEY, userId);
  } catch {
    // Storage is blocked or full: the question comes again at the next sign-in.
  }
}
