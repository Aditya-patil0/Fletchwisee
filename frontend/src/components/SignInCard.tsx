import { useEffect, useEffectEvent, useRef, useState } from 'react';
import { Loader2 } from 'lucide-react';
import { signInWithApple, signInWithGoogle } from '../api/auth';
import type { Dashboard } from '../api/dashboard';
import { isGoogleConfigured, renderGoogleButton } from '../auth/google';
import { isAppleConfigured, signInWithApple as openAppleSignIn } from '../auth/apple';
import { PrivacyShieldIcon } from './Icons';

interface SignInCardProps {
  /** Gets the whole dashboard, which the API returns with the session. */
  onSignedIn: (dashboard: Dashboard) => void;
}

/** Sign-in with Google or Apple, the only ways to sign in. The first sign-in also creates the account. */
export function SignInCard({ onSignedIn }: SignInCardProps) {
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

  const handleAppleSignIn = async () => {
    setError(null);
    setIsSigningIn(true);
    try {
      const response = await openAppleSignIn();
      onSignedIn(await signInWithApple(response.identityToken, response.name));
    } catch (reason) {
      // Apple rejects with a plain object, without a message, when the user closes its window.
      setError(reason instanceof Error ? reason.message : 'Apple sign-in did not finish. Please try again.');
      setIsSigningIn(false);
    }
  };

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
          Sign in or create your account.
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
        <div className="mt-6 flex flex-col gap-3">
          <button
            type="button"
            onClick={() => void handleAppleSignIn()}
            disabled={isSigningIn || !isAppleConfigured}
            className="flex h-[40px] w-full cursor-pointer items-center justify-center gap-2.5 rounded-[24px] bg-black text-[14px] font-semibold text-white disabled:cursor-not-allowed disabled:opacity-60"
          >
            <svg aria-hidden="true" viewBox="0 0 24 24" className="h-[18px] w-[18px] fill-current">
              <path d="M17.05 20.28c-.98.95-2.05.8-3.08.35-1.09-.46-2.09-.48-3.21 0-1.44.62-2.2.44-3.06-.35C2.79 15.25 3.51 7.59 9.05 7.31c1.36.07 2.31.68 3.1.73 1.19-.23 2.33-.88 3.61-.79 1.53.12 2.68.72 3.44 1.81-3.12 1.87-2.38 5.98.48 7.13-.57 1.5-1.31 2.99-2.63 4.09zM12.03 7.25C11.88 5.02 13.69 3.18 15.77 3c.29 2.58-2.34 4.5-3.74 4.25z" />
            </svg>
            Continue with Apple
          </button>
          {/*
            Google draws its own button in here, and it must stay visible: Google ignores clicks on a button that is
            transparent or covered. It stays mounted, so it is still there after an error.
          */}
          <div ref={buttonRef} className="flex min-h-[40px] w-full justify-center" />
          {!isAppleConfigured && (
            <p className="text-center text-[12.5px] text-[#606573]">
              Apple sign-in is not set up yet.
            </p>
          )}
        </div>

        {error && (
          <p className="mt-4 text-[13px] font-medium text-[#DC2626]" role="alert">
            {error}
          </p>
        )}

      </section>

      <div className="mt-0.5 flex items-center justify-center gap-2 text-[12.5px] text-[#A89FC0]">
        <PrivacyShieldIcon className="h-[17px] w-[17px] shrink-0" />
        <span>We never post anything on your behalf.</span>
      </div>
    </div>
  );
}
