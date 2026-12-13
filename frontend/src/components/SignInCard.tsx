import { useEffect, useEffectEvent, useRef, useState } from 'react';
import { Loader2 } from 'lucide-react';
import { signInWithGoogle } from '../api/auth';
import type { Dashboard } from '../api/dashboard';
import { isGoogleConfigured, renderGoogleButton } from '../auth/google';
import { PrivacyShieldIcon } from './Icons';

interface SignInCardProps {
  /** Gets the whole dashboard, which the API returns with the session. */
  onSignedIn: (dashboard: Dashboard) => void;
  /** Opens the app without Google or the API. Only shown in local development. */
  onUseSampleUser: () => void;
}

/** Sign-in with Google, the only way to sign in. The first sign-in also creates the account. */
export function SignInCard({ onSignedIn, onUseSampleUser }: SignInCardProps) {
  const buttonRef = useRef<HTMLDivElement>(null);
  const [error, setError] = useState<string | null>(
    isGoogleConfigured ? null : 'Google sign-in is not set up yet.'
  );
  const [isSigningIn, setIsSigningIn] = useState(false);

  const handleCredential = useEffectEvent(async (credential: string) => {
    setError(null);
    setIsSigningIn(true);
    try {
      onSignedIn(await signInWithGoogle(credential));
    } catch (reason) {
      setError((reason as Error).message);
      setIsSigningIn(false);
    }
  });

  useEffect(() => {
    if (!isGoogleConfigured || !buttonRef.current) return;
    renderGoogleButton(buttonRef.current, (credential) => void handleCredential(credential)).catch(
      () =>
        setError('Could not load Google sign-in. Check your connection or ad blocker, then reload.')
    );
  }, []);

  return (
    <div className="relative z-10 flex w-full max-w-[446px] flex-col gap-3.5">
      <section
        aria-labelledby="sign-in-heading"
        className="w-full overflow-hidden rounded-[18px] bg-white px-7 pt-9 pb-8 text-left shadow-[0_24px_60px_-14px_rgba(6,2,18,0.65)] sm:px-9 sm:pt-10 sm:pb-9"
      >
        <h2
          id="sign-in-heading"
          className="text-[28px] font-extrabold tracking-[-0.03em] text-[#111318] sm:text-[30px]"
        >
          Welcome
        </h2>
        <p className="mt-2 text-[14px] leading-relaxed text-[#606573]">
          Sign in or create your account with Google.
        </p>

        {isSigningIn && (
          <p
            role="status"
            className="mt-6 flex h-[44px] items-center justify-center gap-2.5 text-[14px] font-medium text-[#2A2E39]"
          >
            <Loader2 className="h-[18px] w-[18px] animate-spin text-[#5B45F5]" aria-hidden="true" />
            Signing you in...
          </p>
        )}
        {/* Google draws its button in here. It stays mounted, so it is still there after an error. */}
        {isGoogleConfigured && (
          <div
            ref={buttonRef}
            className={`mt-6 min-h-[44px] justify-center ${isSigningIn ? 'hidden' : 'flex'}`}
          />
        )}
        {/* Without a client id Google draws nothing, so show where its button will be, switched off. */}
        {!isGoogleConfigured && (
          <button
            type="button"
            disabled
            title="Set Google__ClientId to switch Google sign-in on"
            className="mt-6 flex h-[44px] w-full cursor-not-allowed items-center justify-center gap-3 rounded-[9px] border border-[#DADCE0] bg-white text-[14px] font-medium text-[#3C4043] opacity-55"
          >
            <svg aria-hidden="true" viewBox="0 0 48 48" className="h-[18px] w-[18px]">
              <path
                fill="#EA4335"
                d="M24 9.5c3.5 0 6.6 1.2 9 3.6l6.7-6.7C35.6 2.4 30.2 0 24 0 14.6 0 6.6 5.4 2.6 13.2l7.8 6.1C12.3 13.4 17.7 9.5 24 9.5z"
              />
              <path
                fill="#4285F4"
                d="M46.1 24.5c0-1.6-.1-3.1-.4-4.5H24v9h12.4c-.5 2.9-2.2 5.3-4.6 6.9l7.4 5.8c4.3-4 6.9-9.9 6.9-17.2z"
              />
              <path
                fill="#FBBC05"
                d="M10.4 28.7c-.5-1.4-.7-2.9-.7-4.7s.3-3.3.7-4.7l-7.8-6.1C1 16.4 0 20.1 0 24s1 7.6 2.6 10.8l7.8-6.1z"
              />
              <path
                fill="#34A853"
                d="M24 48c6.5 0 11.9-2.1 15.9-5.8l-7.4-5.8c-2.1 1.4-4.8 2.3-8.5 2.3-6.3 0-11.7-4.2-13.6-9.9l-7.8 6.1C6.6 42.6 14.6 48 24 48z"
              />
            </svg>
            Sign in with Google
          </button>
        )}

        {error && (
          <p className="mt-4 text-[13px] font-medium text-[#DC2626]" role="alert">
            {error}
          </p>
        )}

        {import.meta.env.DEV && (
          <button
            type="button"
            onClick={onUseSampleUser}
            className="mt-5 h-[40px] w-full cursor-pointer rounded-[9px] border border-dashed border-[#BFC6D4] text-[13px] font-semibold text-[#545A68] transition-colors hover:bg-[#F9FAFC] focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:outline-none"
          >
            Continue as sample user (development only)
          </button>
        )}
      </section>

      <div className="mt-0.5 flex items-center justify-center gap-2 text-[12.5px] text-[#A89FC0]">
        <PrivacyShieldIcon className="h-[17px] w-[17px] shrink-0" />
        <span>We never post anything on your behalf.</span>
      </div>
    </div>
  );
}
