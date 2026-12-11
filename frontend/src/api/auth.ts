/** The signed-in user, as returned by `GET /api/me` and by every way to sign in. */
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

const TIMEOUT_MS = 15_000;
// Sending an email waits for the mail server, up to 30 seconds.
const EMAIL_TIMEOUT_MS = 40_000;

// Problems the API explains in a way we can show to the user.
const EXPLAINED_STATUSES = [400, 401, 403, 409, 429, 503];

/** Sends JSON. Throws an Error with a message to show to the user. */
async function send(
  url: string,
  body: object,
  { method = 'POST', timeout = TIMEOUT_MS } = {}
): Promise<Response> {
  let response: Response;
  try {
    response = await fetch(url, {
      method,
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
      signal: AbortSignal.timeout(timeout),
    });
  } catch {
    throw new Error('Could not reach Fletchwise. Check your connection and try again.');
  }
  if (response.ok) return response;

  const problem = (await response.json().catch(() => null)) as
    | { title?: string; errors?: object }
    | null;
  // With `errors` it is a message for developers, about the form of the request.
  throw new Error(
    EXPLAINED_STATUSES.includes(response.status) && problem?.title && !problem.errors
      ? problem.title
      : 'Something went wrong. Please try again.'
  );
}

/** Returns the user of the current session, or null if there is none or the API cannot be reached. */
export async function getCurrentUser(): Promise<CurrentUser | null> {
  try {
    const response = await fetch('/api/me', { signal: AbortSignal.timeout(TIMEOUT_MS) });
    return response.ok ? ((await response.json()) as CurrentUser) : null;
  } catch {
    return null;
  }
}

/*
 * Signing in starts a session. The API keeps it in an httpOnly cookie, so there is no token to
 * store here. All of these throw an Error with a message to show to the user.
 */

export async function signInWithGoogle(credential: string): Promise<CurrentUser> {
  return (await send('/api/auth/google', { credential })).json();
}

/** @param login Email or username. */
export async function signInWithPassword(login: string, password: string): Promise<CurrentUser> {
  return (await send('/api/auth/password/sign-in', { login, password })).json();
}

/** Emails a link to choose a password. Does not tell whether the address has an account. */
export async function sendPasswordLink(email: string): Promise<void> {
  await send('/api/auth/password/link', { email }, { timeout: EMAIL_TIMEOUT_MS });
}

export async function getPasswordLink(token: string): Promise<PasswordLink> {
  return (await send('/api/auth/password/link/info', { token })).json();
}

/** Sets the password with the token of an emailed link. Creates the account if it is new. */
export async function setPasswordWithLink(values: {
  token: string;
  password: string;
  username: string;
  fullName: string;
}): Promise<CurrentUser> {
  return (await send('/api/auth/password', values)).json();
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
  return (await send('/api/me/password', values, { method: 'PUT' })).json();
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
