import { send } from './client';
import { readDashboard, type Dashboard } from './dashboard';

/** The signed-in user, as the API knows them. */
export interface CurrentUser {
  id: string;
  email: string;
  fullName: string | null;
  avatarUrl: string | null;
  plan: 'free' | 'pro' | 'premium';
  role: 'user' | 'admin';
  onboardingCompleted: boolean;
  /** Null until the user chooses one, together with a password. */
  username: string | null;
  /** False for someone who only signs in with Google. */
  hasPassword: boolean;
}

/** What the emailed link to choose a password is for. */
export interface PasswordLink {
  email: string;
  isNewAccount: boolean;
  username: string | null;
}

// Sending an email waits for the mail server, up to 30 seconds.
const EMAIL_TIMEOUT_MS = 40_000;

/*
 * Signing in starts a session. The API keeps it in an httpOnly cookie, so there is no token to
 * store here. The answer is the whole dashboard, so no second call is needed. All of these throw an
 * Error with a message to show to the user.
 */

export async function signInWithGoogle(credential: string): Promise<Dashboard> {
  return readDashboard(await send('/api/auth/google', { body: { credential } }));
}

/** @param login Email or username. */
export async function signInWithPassword(login: string, password: string): Promise<Dashboard> {
  return readDashboard(await send('/api/auth/password/sign-in', { body: { login, password } }));
}

/** Emails a link to choose a password. Does not tell whether the address has an account. */
export async function sendPasswordLink(email: string): Promise<void> {
  await send('/api/auth/password/link', { body: { email }, timeout: EMAIL_TIMEOUT_MS });
}

export async function getPasswordLink(token: string): Promise<PasswordLink> {
  return (await send('/api/auth/password/link/info', { body: { token } })).json();
}

/** Sets the password with the token of an emailed link. Creates the account if it is new. */
export async function setPasswordWithLink(values: {
  token: string;
  password: string;
  username: string;
  fullName: string;
}): Promise<Dashboard> {
  return readDashboard(await send('/api/auth/password', { body: values }));
}

/**
 * Changes the password of the signed-in user. Their other sessions end. Setting a first password this way only
 * works within 10 minutes of signing in with Google; after that it needs `sendPasswordLink`.
 */
export async function changePassword(values: {
  newPassword: string;
  currentPassword?: string;
  username?: string;
}): Promise<CurrentUser> {
  return (await send('/api/me/password', { method: 'PUT', body: values })).json();
}

/** Ends the session. Returns false if the API did not confirm it, so the user is still signed in. */
export async function signOut(): Promise<boolean> {
  try {
    await send('/api/auth/logout');
    return true;
  } catch {
    return false;
  }
}
