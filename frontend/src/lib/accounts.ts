/**
 * MOCK account store, for trying the sign-in screens before the API supports auth.
 * WARNING: accounts, including plain-text passwords, are saved in this browser's localStorage.
 * Remove this file when Google sign-in is connected to the API. See docs/frontend.md.
 */
export interface LocalAccount {
  email: string;
  name: string;
  password: string;
  createdAt: string;
}

const ACCOUNTS_KEY = 'fletchwise_accounts_v1';

export function getStoredAccounts(): Record<string, LocalAccount> {
  try {
    const raw = window.localStorage.getItem(ACCOUNTS_KEY);
    if (!raw) return {};
    return JSON.parse(raw) as Record<string, LocalAccount>;
  } catch {
    return {};
  }
}

export function saveStoredAccount(account: LocalAccount): void {
  const accounts = getStoredAccounts();
  accounts[account.email.toLowerCase()] = account;
  try {
    window.localStorage.setItem(ACCOUNTS_KEY, JSON.stringify(accounts));
  } catch {
    // Ignore storage quota errors in restricted sandboxes
  }
}

export function findAccountByEmail(email: string): LocalAccount | null {
  const accounts = getStoredAccounts();
  return accounts[email.trim().toLowerCase()] ?? null;
}

/** Deletes the account, with its password. Returns false if the browser refused. */
export function deleteStoredAccount(email: string): boolean {
  const accounts = getStoredAccounts();
  delete accounts[email.trim().toLowerCase()];
  try {
    window.localStorage.setItem(ACCOUNTS_KEY, JSON.stringify(accounts));
    return true;
  } catch {
    return false;
  }
}
