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
}

/*
 * Signing in with Google, the only way in, starts a session. The API keeps it in an httpOnly cookie, so there is no token to
 * store here. The answer is the whole dashboard, so no second call is needed. It throws an Error with a message to
 * show to the user.
 */

export async function signInWithGoogle(credential: string): Promise<Dashboard> {
  return readDashboard(await send('/api/auth/google', { body: { credential } }));
}

export async function signInWithApple(
  identityToken: string,
  name: string | null
): Promise<Dashboard> {
  return readDashboard(
    await send('/api/auth/apple', { body: { identityToken, name } })
  );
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
