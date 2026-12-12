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
