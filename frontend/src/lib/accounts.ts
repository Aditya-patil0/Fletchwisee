// Local account vault for interactive frontend sign-up, sign-in, and password recovery flows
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
