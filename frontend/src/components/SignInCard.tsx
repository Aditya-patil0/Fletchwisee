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
  /** Opens the app without Google or the API. Only shown in local development. */
}

/** Sign-in with Google, the only way to sign in. The first sign-in also creates the account. */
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

  const handleAppleSignIn = useEffectEvent(async () => {
    setError(null);
    setIsSigningIn(true);
    try {
      const response = await openAppleSignIn();
      onSignedIn(await signInWithApple(response.identityToken, response.name));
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
          {isAppleConfigured && (
            <button
              type="button"
              onClick={() => void handleAppleSignIn()}
              disabled={isSigningIn}
              className="flex h-[48px] w-full items-center justify-center gap-2.5 rounded-[24px] bg-black text-[14px] font-semibold text-white disabled:cursor-not-allowed disabled:opacity-60"
            >
              <svg aria-hidden="true" viewBox="0 0 24 24" className="h-[18px] w-[18px] fill-current">
                <path d="M17.05 20.28c-.98.95-2.05.8-3.08.35-1.09-.46-2.09-.48-3.21 0-1.44.62-2.2.44-3.06-.35C2.79 15.25 3.51 7.59 9.05 7.31c1.36.07 2.31.68 3.1.73 1.19-.23 2.33-.88 3.61-.79 1.53.12 2.68.72 3.44 1.81-3.12 1.87-2.38 5.98.48 7.13-.57 1.5-1.31 2.99-2.63 4.09zM12.03 7.25C11.88 5.02 13.69 3.18 15.77 3c.29 2.58-2.34 4.5-3.74 4.25z" />
              </svg>
              Sign up with Apple
            </button>
          )}
          {!isAppleConfigured && (
            <button
              type="button"
              disabled
              title="Set Apple__ClientId to switch Apple sign-in on"
              className="flex h-[48px] w-full cursor-not-allowed items-center justify-center gap-2.5 rounded-[24px] bg-black text-[14px] font-semibold text-white opacity-55"
            >
              <svg aria-hidden="true" viewBox="0 0 24 24" className="h-[18px] w-[18px] fill-current">
                <path d="M17.05 20.28c-.98.95-2.05.8-3.08.35-1.09-.46-2.09-.48-3.21 0-1.44.62-2.2.44-3.06-.35C2.79 15.25 3.51 7.59 9.05 7.31c1.36.07 2.31.68 3.1.73 1.19-.23 2.33-.88 3.61-.79 1.53.12 2.68.72 3.44 1.81-3.12 1.87-2.38 5.98.48 7.13-.57 1.5-1.31 2.99-2.63 4.09zM12.03 7.25C11.88 5.02 13.69 3.18 15.77 3c.29 2.58-2.34 4.5-3.74 4.25z" />
              </svg>
              Sign up with Apple
            </button>
          )}
          {/* Google draws its button in here. It stays mounted, so it is still there after an error. */}
          {isGoogleConfigured && (
            <div
              ref={buttonRef}
              className={`min-h-[48px] justify-center [&>div]:h-[48px] [&>div]:w-full [&>iframe]:rounded-[24px] ${isSigningIn ? 'hidden' : 'flex'}`}
            />
          )}
        </div>
        {/* Without a client id Google draws nothing, so show where its button will be, switched off. */}
        {!isGoogleConfigured && (
          <button
            type="button"
            disabled
            title="Set Google__ClientId to switch Google sign-in on"
            className="mt-0 flex h-[48px] w-full cursor-not-allowed items-center justify-center gap-3 rounded-[24px] border-2 border-[#6B7280] bg-white text-[14px] font-medium text-[#3C4043] opacity-55"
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

      </section>

      <div className="mt-0.5 flex items-center justify-center gap-2 text-[12.5px] text-[#A89FC0]">
        <PrivacyShieldIcon className="h-[17px] w-[17px] shrink-0" />
        <span>We never post anything on your behalf.</span>
      </div>
    </div>
  );
}
