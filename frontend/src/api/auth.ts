/** The signed-in user, as returned by `GET /api/me` and `POST /api/auth/google`. */
export interface CurrentUser {
  id: string;
  email: string;
  fullName: string | null;
  avatarUrl: string | null;
  plan: 'free' | 'pro' | 'premium';
  role: 'user' | 'admin';
  onboardingCompleted: boolean;
}

const TIMEOUT_MS = 15_000;

// Sign-in problems the API explains in a way we can show to the user.
const EXPLAINED_STATUSES = [401, 403, 409, 503];

/** Returns the user of the current session, or null if there is none or the API cannot be reached. */
export async function getCurrentUser(): Promise<CurrentUser | null> {
  try {
    const response = await fetch('/api/me', { signal: AbortSignal.timeout(TIMEOUT_MS) });
    return response.ok ? ((await response.json()) as CurrentUser) : null;
  } catch {
    return null;
  }
}

/**
 * Exchanges a Google ID token for a session. The API keeps the session in an httpOnly cookie, so
 * there is no token to store here. Throws an Error with a message to show to the user.
 */
export async function signInWithGoogle(credential: string): Promise<CurrentUser> {
  let response: Response;
  try {
    response = await fetch('/api/auth/google', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ credential }),
      signal: AbortSignal.timeout(TIMEOUT_MS),
    });
  } catch {
    throw new Error('Could not reach Fletchwise. Check your connection and try again.');
  }
  if (response.ok) return (await response.json()) as CurrentUser;

  const problem = (await response.json().catch(() => null)) as { title?: string } | null;
  throw new Error(
    EXPLAINED_STATUSES.includes(response.status) && problem?.title
      ? problem.title
      : 'Something went wrong. Please try again.'
  );
}

/** Ends the session. Returns false if the API did not confirm it, so the user is still signed in. */
export async function signOut(): Promise<boolean> {
  try {
    const response = await fetch('/api/auth/logout', {
      method: 'POST',
      signal: AbortSignal.timeout(TIMEOUT_MS),
    });
    return response.ok;
  } catch {
    return false;
  }
}
