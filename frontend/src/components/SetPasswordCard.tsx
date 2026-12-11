import { useEffect, useState } from 'react';
import { Loader2 } from 'lucide-react';
import {
  changePassword,
  getPasswordLink,
  setPasswordWithLink,
  type CurrentUser,
  type PasswordLink,
} from '../api/auth';
import type { Dashboard } from '../api/dashboard';
import { AuthCard } from './AuthCard';
import { NewPasswordForm } from './NewPasswordForm';

interface SetPasswordCardProps {
  onSignedIn: (dashboard: Dashboard) => void;
  /** Goes to the sign-in screen, to ask for a new link. */
  onGiveUp: () => void;
}

/** The page behind the emailed link: finishes a sign-up, or replaces a forgotten password. */
export function SetPasswordCard({ onSignedIn, onGiveUp }: SetPasswordCardProps) {
  // After "#", so the token was never sent to a server.
  const [token] = useState(() => new URLSearchParams(window.location.hash.slice(1)).get('token') ?? '');
  const [link, setLink] = useState<PasswordLink | null>(null);
  const [error, setError] = useState<string | null>(
    token
      ? null
      : 'Please open the link from the email again, or ask for a new one if it does not work.'
  );

  // The token works like a password, so it must not stay in the address or the browser's history.
  useEffect(() => {
    window.history.replaceState(window.history.state, '', window.location.pathname);
  }, []);

  useEffect(() => {
    if (!token) return;
    let ignore = false;
    getPasswordLink(token).then(
      (result) => !ignore && setLink(result),
      (reason: Error) => !ignore && setError(reason.message)
    );
    return () => {
      ignore = true;
    };
  }, [token]);

  if (error) {
    return (
      <AuthCard title="Link not working" description={error}>
        <button
          type="button"
          onClick={onGiveUp}
          className="h-[44px] w-full cursor-pointer rounded-[9px] bg-[#2563EB] text-[14px] font-semibold text-white hover:bg-[#1D4ED8]"
        >
          Go to sign-in
        </button>
      </AuthCard>
    );
  }
  if (!link) {
    return (
      <Loader2 role="status" aria-label="Loading" className="h-7 w-7 animate-spin text-[#8B6BFF]" />
    );
  }

  return (
    <AuthCard
      title={link.isNewAccount ? 'Create your account' : 'Choose a new password'}
      description={`For ${link.email}`}
    >
      <NewPasswordForm
        askFullName={link.isNewAccount}
        askUsername={!link.username}
        submitLabel={link.isNewAccount ? 'Create account' : 'Save password'}
        onSubmit={async ({ password, username, fullName }) =>
          onSignedIn(await setPasswordWithLink({ token, password, username, fullName }))
        }
      />
    </AuthCard>
  );
}

interface FirstPasswordCardProps {
  user: CurrentUser;
  onDone: (user: CurrentUser) => void;
  onSkip: () => void;
}

/** Offers a password to someone who just signed in with Google and has none yet. */
export function FirstPasswordCard({ user, onDone, onSkip }: FirstPasswordCardProps) {
  return (
    <AuthCard
      title="Set a password"
      description="Then you can also sign in without Google. You can do this later from your profile."
    >
      <NewPasswordForm
        askUsername={!user.username}
        submitLabel="Set password"
        onSubmit={async ({ password, username }) =>
          onDone(await changePassword({ newPassword: password, username }))
        }
        cancelLabel="Not now"
        onCancel={onSkip}
      />
    </AuthCard>
  );
}
