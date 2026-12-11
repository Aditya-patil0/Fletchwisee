import React, { useEffect, useEffectEvent, useRef, useState } from 'react';
import { Loader2 } from 'lucide-react';
import {
  sendPasswordLink,
  signInWithGoogle,
  signInWithPassword,
} from '../api/auth';
import type { Dashboard } from '../api/dashboard';
import { isGoogleConfigured, renderGoogleButton } from '../auth/google';
import { AuthCard } from './AuthCard';
import { PrivacyShieldIcon } from './Icons';
import { PasswordField } from './PasswordField';
import { TextField } from './TextField';

interface SignInCardProps {
  onSignedIn: (dashboard: Dashboard) => void;
  /** Opens the app without Google or the API. Only shown in local development. */
  onUseSampleUser: () => void;
}

/** What the card shows: signing in, or asking for the emailed link to sign up or to replace a password. */
type Mode = 'sign-in' | 'sign-up' | 'forgot';

const LINK_TEXT = {
  'sign-up': {
    title: 'Create your account',
    description: 'We will email you a link to choose your username and password.',
  },
  forgot: {
    title: 'Forgot your password?',
    description: 'We will email you a link to choose a new one.',
  },
};

const submitClass =
  'inline-flex h-[44px] w-full cursor-pointer items-center justify-center gap-2 rounded-[9px] bg-[#2563EB] text-[14px] font-semibold text-white transition-colors hover:bg-[#1D4ED8] focus-visible:ring-2 focus-visible:ring-[#2563EB] focus-visible:ring-offset-2 focus-visible:outline-none disabled:cursor-default disabled:opacity-70';
const linkClass =
  'cursor-pointer rounded-sm text-[13px] font-semibold text-[#2563EB] hover:underline focus-visible:ring-2 focus-visible:ring-[#5B45F5] focus-visible:outline-none';

/** Sign-in with Google or with a password. The first Google sign-in also creates the account. */
export function SignInCard({ onSignedIn, onUseSampleUser }: SignInCardProps) {
  const buttonRef = useRef<HTMLDivElement>(null);
  const [mode, setMode] = useState<Mode>('sign-in');
  const [login, setLogin] = useState('');
  const [password, setPassword] = useState('');
  const [email, setEmail] = useState('');
  const [sentTo, setSentTo] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [isBusy, setIsBusy] = useState(false);

  /** Runs one request, and shows its error. After success the card keeps waiting for the next page. */
  const run = async (request: () => Promise<void>) => {
    setError(null);
    setIsBusy(true);
    try {
      await request();
    } catch (reason) {
      setError((reason as Error).message);
      setIsBusy(false);
    }
  };

  const handleCredential = useEffectEvent((credential: string) => {
    void run(async () => onSignedIn(await signInWithGoogle(credential)));
  });

  // Draws the button again after coming back from another mode, which removes it.
  useEffect(() => {
    if (mode !== 'sign-in' || !isGoogleConfigured || !buttonRef.current) return;
    renderGoogleButton(buttonRef.current, (credential) => handleCredential(credential)).catch(() =>
      setError('Could not load Google sign-in. Check your connection or ad blocker, then reload.')
    );
  }, [mode]);

  const open = (next: Mode) => {
    setMode(next);
    setError(null);
    setSentTo(null);
  };

  const handlePasswordSignIn = (e: React.FormEvent) => {
    e.preventDefault();
    if (!login.trim() || !password) return setError('Enter your email or username, and your password.');
    void run(async () => onSignedIn(await signInWithPassword(login.trim(), password)));
  };

  const handleSendLink = (e: React.FormEvent) => {
    e.preventDefault();
    const address = email.trim();
    if (!/^\S+@\S+$/.test(address)) return setError('Enter a valid email address.');
    void run(async () => {
      await sendPasswordLink(address);
      setSentTo(address);
      setIsBusy(false);
    });
  };

  const errorText = error && (
    <p className="text-[13px] font-medium text-[#DC2626]" role="alert">
      {error}
    </p>
  );
  const spinner = isBusy && <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />;

  if (mode !== 'sign-in') {
    const back = (
      <button type="button" onClick={() => open('sign-in')} className={`${linkClass} self-center`}>
        Back to sign-in
      </button>
    );
    return sentTo ? (
      <AuthCard
        title="Check your email"
        description={`If ${sentTo} can be used, a link is on its way. It works once, for one hour. Also look in your spam folder.`}
      >
        <div className="flex flex-col">{back}</div>
      </AuthCard>
    ) : (
      <AuthCard {...LINK_TEXT[mode]}>
        <form noValidate onSubmit={handleSendLink} className="flex flex-col gap-4">
          <TextField
            id="link-email"
            label="Email"
            type="email"
            autoComplete="email"
            maxLength={320}
            value={email}
            onChange={setEmail}
          />
          {errorText}
          <button type="submit" disabled={isBusy} className={submitClass}>
            {spinner}
            Email me a link
          </button>
          {back}
        </form>
      </AuthCard>
    );
  }

  return (
    <div className="relative z-10 flex w-full max-w-[446px] flex-col gap-3.5">
      <AuthCard title="Welcome" description="Sign in, or create your account with Google or your email.">
        {/* Google draws its button in here. */}
        {isGoogleConfigured && (
          <>
            <div ref={buttonRef} className="flex min-h-[44px] justify-center" />
            <div className="my-5 flex items-center gap-3 text-[12px] text-[#606573]">
              <span className="h-px flex-1 bg-[#E1E5EE]" />
              or
              <span className="h-px flex-1 bg-[#E1E5EE]" />
            </div>
          </>
        )}

        <form noValidate onSubmit={handlePasswordSignIn} className="flex flex-col gap-4">
          <TextField
            id="login"
            label="Email or username"
            autoComplete="username"
            autoCapitalize="none"
            spellCheck={false}
            maxLength={320}
            value={login}
            onChange={setLogin}
          />
          <PasswordField id="password" label="Password" value={password} onChange={setPassword} />
          {errorText}
          <button type="submit" disabled={isBusy} className={submitClass}>
            {spinner}
            Sign in
          </button>
        </form>

        <div className="mt-4 flex flex-wrap justify-between gap-2">
          <button type="button" onClick={() => open('sign-up')} className={linkClass}>
            Create an account
          </button>
          <button type="button" onClick={() => open('forgot')} className={linkClass}>
            Forgot password?
          </button>
        </div>

        {import.meta.env.DEV && (
          <button
            type="button"
            onClick={onUseSampleUser}
            className="mt-5 h-[40px] w-full cursor-pointer rounded-[9px] border border-dashed border-[#BFC6D4] text-[13px] font-semibold text-[#545A68] transition-colors hover:bg-[#F9FAFC] focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:outline-none"
          >
            Continue as sample user (development only)
          </button>
        )}
      </AuthCard>

      <div className="mt-0.5 flex items-center justify-center gap-2 text-[12.5px] text-[#A89FC0]">
        <PrivacyShieldIcon className="h-[17px] w-[17px] shrink-0" />
        <span>We never post anything on your behalf.</span>
      </div>
    </div>
  );
}
