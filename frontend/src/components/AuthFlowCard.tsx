import React, { useState } from 'react';
import { AnimatePresence, motion } from 'motion/react';
import {
  ArrowLeft,
  ChevronRight,
  Eye,
  EyeOff,
  KeyRound,
  Loader2,
  UserPlus,
} from 'lucide-react';
import { GoogleGIcon, PrivacyShieldIcon } from './Icons';
import { OtpInput } from './OtpInput';
import { findAccountByEmail, saveStoredAccount, type LocalAccount } from '../lib/accounts';

type AuthView = 'welcome' | 'password' | 'options' | 'signup' | 'forgot';

type ForgotStep = 'identify' | 'verify';

export interface AuthenticatedPayload {
  email: string;
  name: string;
  method: 'google' | 'password';
}

interface AuthFlowCardProps {
  onNotify: (message: string) => void;
  onAuthenticated: (user: AuthenticatedPayload) => void;
}

const EMAIL_REGEX = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

function deriveNameFromEmail(rawEmail: string): string {
  const localPart = rawEmail.split('@')[0] || '';
  const cleaned = localPart
    .replace(/[._-]+/g, ' ')
    .replace(/\d+/g, ' ')
    .trim();
  if (!cleaned) return '';
  return cleaned
    .split(/\s+/)
    .filter(Boolean)
    .map((word) => word.charAt(0).toUpperCase() + word.slice(1).toLowerCase())
    .join(' ');
}

/**
 * Sign-in, sign-up and password reset, shown one step at a time (see `AuthView`).
 * All auth here is a MOCK: nothing is sent to the API, and the short timeouts only imitate a network call.
 */
export function AuthFlowCard({ onNotify, onAuthenticated }: AuthFlowCardProps) {
  const [view, setView] = useState<AuthView>('welcome');
  const [email, setEmail] = useState('');
  const [fullName, setFullName] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);

  // Forgot password state (email recovery code)
  const [forgotStep, setForgotStep] = useState<ForgotStep>('identify');
  const [otpCode, setOtpCode] = useState('');
  const [emailRecoveryCode, setEmailRecoveryCode] = useState('');
  const [newPassword, setNewPassword] = useState('');

  // Status state
  const [error, setError] = useState<string | null>(null);
  const [isLoading, setIsLoading] = useState(false);
  const [isGoogleLoading, setIsGoogleLoading] = useState(false);

  const resetTransient = () => {
    setError(null);
    setOtpCode('');
  };

  const navigateTo = (nextView: AuthView) => {
    resetTransient();
    setView(nextView);
  };

  const handleEmailNext = (e: React.FormEvent) => {
    e.preventDefault();
    const trimmed = email.trim();
    if (!trimmed) {
      setError('Enter your email address to continue.');
      return;
    }
    if (!EMAIL_REGEX.test(trimmed)) {
      setError('Please enter a valid email address.');
      return;
    }
    setEmail(trimmed);
    setPassword('');
    setShowPassword(false);
    navigateTo('password');
  };

  // MOCK: an unknown email is registered with whatever password was typed.
  const handlePasswordSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (password.length < 6) {
      setError('Enter your password (at least 6 characters).');
      return;
    }

    const normalizedEmail = email.trim();
    const existing = findAccountByEmail(normalizedEmail);
    if (existing && existing.password !== password) {
      setError('Incorrect password. Try again or reset your password.');
      return;
    }

    setError(null);
    setIsLoading(true);

    window.setTimeout(() => {
      setIsLoading(false);
      const resolvedName =
        existing?.name || fullName.trim() || deriveNameFromEmail(normalizedEmail) || 'Fletchwise User';

      const account: LocalAccount = {
        email: normalizedEmail,
        name: resolvedName,
        password: existing?.password || password,
        createdAt: existing?.createdAt || new Date().toISOString(),
      };
      saveStoredAccount(account);

      onAuthenticated({
        email: account.email,
        name: account.name,
        method: 'password',
      });
    }, 220);
  };

  // MOCK: does not contact Google. Uses the typed email, or a sample user if there is none.
  const handleGoogleSignIn = () => {
    if (isGoogleLoading || isLoading) return;
    setError(null);
    setIsGoogleLoading(true);

    window.setTimeout(() => {
      setIsGoogleLoading(false);
      const googleEmail =
        email.trim() && EMAIL_REGEX.test(email.trim())
          ? email.trim()
          : 'sai.kumar@gmail.com';
      const existing = findAccountByEmail(googleEmail);
      const derivedName = existing?.name || deriveNameFromEmail(googleEmail) || 'Sai Kumar';
      onAuthenticated({
        email: googleEmail,
        name: derivedName,
        method: 'google',
      });
    }, 360);
  };

  // MOCK: saves the account in localStorage.
  const handleSignUpSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const trimmedEmail = email.trim();
    const trimmedName = fullName.trim();

    if (!trimmedName) {
      setError('Enter your full name.');
      return;
    }
    if (!EMAIL_REGEX.test(trimmedEmail)) {
      setError('Enter a valid email address.');
      return;
    }
    if (password.length < 8) {
      setError('Password must be at least 8 characters.');
      return;
    }
    if (password !== confirmPassword) {
      setError('Passwords do not match.');
      return;
    }

    setError(null);
    setIsLoading(true);

    window.setTimeout(() => {
      setIsLoading(false);
      const account: LocalAccount = {
        email: trimmedEmail,
        name: trimmedName,
        password,
        createdAt: new Date().toISOString(),
      };
      saveStoredAccount(account);

      onAuthenticated({
        email: account.email,
        name: account.name,
        method: 'password',
      });
    }, 220);
  };

  const handleStartForgotPassword = () => {
    setForgotStep('identify');
    setNewPassword('');
    setEmailRecoveryCode('');
    setShowPassword(false);
    navigateTo('forgot');
  };

  const handleForgotContinue = (e: React.FormEvent) => {
    e.preventDefault();
    const trimmed = email.trim();
    if (!EMAIL_REGEX.test(trimmed)) {
      setError('Enter the email address associated with your account.');
      return;
    }
    setEmail(trimmed);
    setError(null);

    // MOCK: the code is created here and shown on screen. A real one must be created and emailed by the server.
    const generated = Math.floor(100000 + Math.random() * 900000).toString();
    setEmailRecoveryCode(generated);
    onNotify(`Recovery code sent to ${trimmed} (demo code: ${generated}).`);
    setOtpCode('');
    setForgotStep('verify');
  };

  const handleForgotResetSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (otpCode.length !== 6) {
      setError('Enter the 6-digit verification code.');
      return;
    }
    if (newPassword.length < 8) {
      setError('New password must be at least 8 characters.');
      return;
    }

    setError(null);
    setIsLoading(true);

    const verified = otpCode === emailRecoveryCode;

    window.setTimeout(() => {
      setIsLoading(false);
      if (!verified) {
        setError('Invalid email verification code. Please check and try again.');
        return;
      }

      const existing = findAccountByEmail(email);
      saveStoredAccount({
        email: email.trim(),
        name: existing?.name || deriveNameFromEmail(email.trim()) || email.trim().split('@')[0],
        password: newPassword,
        createdAt: existing?.createdAt || new Date().toISOString(),
      });

      setPassword('');
      setNewPassword('');
      setForgotStep('identify');
      navigateTo('welcome');
      onNotify('Password updated successfully. You can now sign in.');
    }, 280);
  };

  const isOnPrimarySignIn = view === 'welcome';

  return (
    <div className="relative z-10 flex w-full max-w-[446px] flex-col gap-3.5">
      {/* Main White Auth Card */}
      <section
        aria-live="polite"
        className="w-full overflow-hidden rounded-[18px] bg-white px-7 pt-9 pb-8 text-left shadow-[0_24px_60px_-14px_rgba(6,2,18,0.65)] sm:px-9 sm:pt-10 sm:pb-9"
      >
        <AnimatePresence mode="wait" initial={false}>
          {/* 1. WELCOME / EMAIL ENTRY */}
          {view === 'welcome' && (
            <motion.div
              key="welcome"
              initial={{ opacity: 0, x: -10 }}
              animate={{ opacity: 1, x: 0 }}
              exit={{ opacity: 0, x: 10 }}
              transition={{ duration: 0.16, ease: [0.16, 1, 0.3, 1] }}
            >
              <h2 className="text-[28px] sm:text-[30px] font-extrabold tracking-[-0.03em] text-[#111318]">
                Welcome
              </h2>

              <form onSubmit={handleEmailNext} className="mt-6" noValidate>
                <div>
                  <label htmlFor="signin-email" className="sr-only">
                    Email address
                  </label>
                  <input
                    id="signin-email"
                    type="email"
                    autoComplete="email"
                    value={email}
                    onChange={(e) => {
                      setEmail(e.target.value);
                      if (error) setError(null);
                    }}
                    placeholder="someone@example.com"
                    className={`w-full border-b bg-transparent pb-2.5 pt-1 text-[15px] text-[#14171F] placeholder:text-[#969CAA] transition-colors focus:outline-none ${
                      error
                        ? 'border-[#DC2626] focus:border-[#DC2626]'
                        : 'border-[#C6CBD7] focus:border-[#6246EA]'
                    }`}
                  />
                </div>

                {error && (
                  <p className="mt-2 text-[12.5px] font-medium text-[#DC2626]" role="alert">
                    {error}
                  </p>
                )}

                <div className="mt-4 flex flex-wrap items-center justify-between gap-3">
                  <button
                    type="button"
                    onClick={handleStartForgotPassword}
                    className="cursor-pointer rounded-sm text-[13px] font-medium text-[#4F46E5] transition-colors hover:text-[#3B32C9] hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#6B52F6]"
                  >
                    Can&apos;t access your account?
                  </button>

                  <button
                    type="submit"
                    className="inline-flex h-[40px] min-w-[104px] cursor-pointer items-center justify-center rounded-[9px] bg-[#5B45F5] px-6 text-[14px] font-semibold text-white shadow-[0_2px_8px_rgba(91,69,245,0.28)] transition-all duration-150 hover:bg-[#4B35E5] active:scale-[0.98] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:ring-offset-2 whitespace-nowrap"
                  >
                    Next
                  </button>
                </div>
              </form>

              {/* Divider */}
              <div className="my-6 flex items-center gap-3">
                <div className="h-px flex-1 bg-[#E7E9F0]" />
                <span className="text-[12px] font-medium text-[#8C92A4]">or</span>
                <div className="h-px flex-1 bg-[#E7E9F0]" />
              </div>

              {/* Continue with Google */}
              <button
                type="button"
                onClick={handleGoogleSignIn}
                disabled={isGoogleLoading}
                className="flex h-[48px] w-full cursor-pointer items-center justify-center gap-3 rounded-[10px] border border-[#D8DCE6] bg-white px-5 text-[14.5px] font-semibold text-[#1B1E26] shadow-[0_1px_2px_rgba(16,24,40,0.04)] transition-all duration-150 hover:border-[#BFC6D4] hover:bg-[#F9FAFC] active:scale-[0.99] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:ring-offset-2 disabled:cursor-wait disabled:opacity-80"
              >
                {isGoogleLoading ? (
                  <>
                    <Loader2 className="h-[18px] w-[18px] animate-spin text-[#5B45F5]" aria-hidden="true" />
                    <span className="whitespace-nowrap">Connecting with Google...</span>
                  </>
                ) : (
                  <>
                    <GoogleGIcon className="h-[18px] w-[18px] shrink-0" />
                    <span className="whitespace-nowrap">Continue with Google</span>
                  </>
                )}
              </button>
            </motion.div>
          )}

          {/* 2. PASSWORD STEP */}
          {view === 'password' && (
            <motion.div
              key="password"
              initial={{ opacity: 0, x: 14 }}
              animate={{ opacity: 1, x: 0 }}
              exit={{ opacity: 0, x: -14 }}
              transition={{ duration: 0.16, ease: [0.16, 1, 0.3, 1] }}
            >
              <button
                type="button"
                onClick={() => navigateTo('welcome')}
                className="inline-flex max-w-full cursor-pointer items-center gap-1.5 rounded-md text-[13px] font-medium text-[#545A68] transition-colors hover:text-[#111318] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#6B52F6]"
              >
                <ArrowLeft className="h-3.5 w-3.5 shrink-0" />
                <span className="truncate">{email}</span>
              </button>

              <h2 className="mt-3 text-[24px] font-extrabold tracking-[-0.025em] text-[#111318]">
                Enter password
              </h2>

              <form onSubmit={handlePasswordSubmit} className="mt-5" noValidate>
                <div className="relative">
                  <label htmlFor="signin-password" className="sr-only">
                    Password
                  </label>
                  <input
                    id="signin-password"
                    type={showPassword ? 'text' : 'password'}
                    autoComplete="current-password"
                    autoFocus
                    value={password}
                    onChange={(e) => {
                      setPassword(e.target.value);
                      if (error) setError(null);
                    }}
                    placeholder="Password"
                    className={`w-full border-b bg-transparent pb-2.5 pt-1 pr-9 text-[15px] text-[#14171F] placeholder:text-[#969CAA] transition-colors focus:outline-none ${
                      error
                        ? 'border-[#DC2626] focus:border-[#DC2626]'
                        : 'border-[#C6CBD7] focus:border-[#6246EA]'
                    }`}
                  />
                  <button
                    type="button"
                    onClick={() => setShowPassword((prev) => !prev)}
                    aria-label={showPassword ? 'Hide password' : 'Show password'}
                    className="absolute right-0 top-1 flex h-8 w-8 cursor-pointer items-center justify-center rounded-md text-[#7B8294] hover:text-[#111318]"
                  >
                    {showPassword ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
                  </button>
                </div>

                {error && (
                  <p className="mt-2 text-[12.5px] font-medium text-[#DC2626]" role="alert">
                    {error}
                  </p>
                )}

                <div className="mt-5 flex items-center justify-between gap-3">
                  <button
                    type="button"
                    onClick={handleStartForgotPassword}
                    className="cursor-pointer text-[13px] font-medium text-[#4F46E5] transition-colors hover:text-[#3B32C9] hover:underline"
                  >
                    Forgot password?
                  </button>

                  <button
                    type="submit"
                    disabled={isLoading}
                    className="inline-flex h-[40px] min-w-[116px] cursor-pointer items-center justify-center gap-2 rounded-[9px] bg-[#5B45F5] px-5 text-[14px] font-semibold text-white shadow-[0_2px_8px_rgba(91,69,245,0.28)] transition-all duration-150 hover:bg-[#4B35E5] active:scale-[0.98] disabled:opacity-80 whitespace-nowrap"
                  >
                    {isLoading ? (
                      <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                    ) : (
                      'Sign in'
                    )}
                  </button>
                </div>
              </form>
            </motion.div>
          )}

          {/* 3. SIGN-IN OPTIONS MENU */}
          {view === 'options' && (
            <motion.div
              key="options"
              initial={{ opacity: 0, x: 14 }}
              animate={{ opacity: 1, x: 0 }}
              exit={{ opacity: 0, x: -14 }}
              transition={{ duration: 0.16, ease: [0.16, 1, 0.3, 1] }}
            >
              <button
                type="button"
                onClick={() => navigateTo('welcome')}
                className="inline-flex cursor-pointer items-center gap-1.5 text-[13px] font-medium text-[#545A68] transition-colors hover:text-[#111318]"
              >
                <ArrowLeft className="h-3.5 w-3.5" />
                <span>Back</span>
              </button>

              <h2 className="mt-3 text-[24px] font-extrabold tracking-[-0.025em] text-[#111318]">
                Sign-in options
              </h2>
              <p className="mt-1 text-[13.5px] text-[#606573]">
                Choose how you want to sign in or recover access
              </p>

              <div className="mt-5 divide-y divide-[#ECEEF4] border-t border-b border-[#ECEEF4]">
                <button
                  type="button"
                  onClick={() => {
                    setPassword('');
                    setConfirmPassword('');
                    setShowPassword(false);
                    navigateTo('signup');
                  }}
                  className="group -mx-2 flex w-full cursor-pointer items-center gap-3.5 rounded-lg px-2 py-3.5 text-left transition-colors hover:bg-[#F8F7FF]"
                >
                  <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-[#EEF4FF] text-[#3B6AF5]">
                    <UserPlus className="h-[18px] w-[18px]" />
                  </span>
                  <div className="min-w-0 flex-1">
                    <p className="text-[14px] font-semibold text-[#181B22]">
                      Create an account
                    </p>
                    <p className="text-[12px] text-[#6B7180]">
                      Sign up with your email and password
                    </p>
                  </div>
                  <ChevronRight className="h-4 w-4 shrink-0 text-[#9BA1B2] transition-transform group-hover:translate-x-0.5" />
                </button>

                <button
                  type="button"
                  onClick={handleStartForgotPassword}
                  className="group -mx-2 flex w-full cursor-pointer items-center gap-3.5 rounded-lg px-2 py-3.5 text-left transition-colors hover:bg-[#F8F7FF]"
                >
                  <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-[#FFF4EC] text-[#EA6D1F]">
                    <KeyRound className="h-[18px] w-[18px]" />
                  </span>
                  <div className="min-w-0 flex-1">
                    <p className="text-[14px] font-semibold text-[#181B22]">
                      Forgot password
                    </p>
                    <p className="text-[12px] text-[#6B7180]">
                      Reset your password with an email verification code
                    </p>
                  </div>
                  <ChevronRight className="h-4 w-4 shrink-0 text-[#9BA1B2] transition-transform group-hover:translate-x-0.5" />
                </button>

                <button
                  type="button"
                  onClick={handleGoogleSignIn}
                  disabled={isGoogleLoading}
                  className="group -mx-2 flex w-full cursor-pointer items-center gap-3.5 rounded-lg px-2 py-3.5 text-left transition-colors hover:bg-[#F8F7FF] disabled:opacity-75"
                >
                  <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg border border-[#E5E7EF] bg-white">
                    {isGoogleLoading ? (
                      <Loader2 className="h-4 w-4 animate-spin text-[#5B45F5]" />
                    ) : (
                      <GoogleGIcon className="h-[17px] w-[17px]" />
                    )}
                  </span>
                  <div className="min-w-0 flex-1">
                    <p className="text-[14px] font-semibold text-[#181B22]">
                      Continue with Google
                    </p>
                    <p className="text-[12px] text-[#6B7180]">
                      Instant passwordless sign-in with Google
                    </p>
                  </div>
                  <ChevronRight className="h-4 w-4 shrink-0 text-[#9BA1B2] transition-transform group-hover:translate-x-0.5" />
                </button>
              </div>
            </motion.div>
          )}

          {/* 4. SIGN UP */}
          {view === 'signup' && (
            <motion.div
              key="signup"
              initial={{ opacity: 0, x: 14 }}
              animate={{ opacity: 1, x: 0 }}
              exit={{ opacity: 0, x: -14 }}
              transition={{ duration: 0.16, ease: [0.16, 1, 0.3, 1] }}
            >
              <button
                type="button"
                onClick={() => navigateTo('options')}
                className="inline-flex cursor-pointer items-center gap-1.5 text-[13px] font-medium text-[#545A68] transition-colors hover:text-[#111318]"
              >
                <ArrowLeft className="h-3.5 w-3.5" />
                <span>Sign-in options</span>
              </button>

              <h2 className="mt-3 text-[24px] font-extrabold tracking-[-0.025em] text-[#111318]">
                Create account
              </h2>
              <p className="mt-1 text-[13.5px] text-[#606573]">
                Set up your credentials to get started with Fletchwise
              </p>

              <form onSubmit={handleSignUpSubmit} className="mt-5 space-y-4" noValidate>
                <div>
                  <label htmlFor="signup-name" className="block text-[12px] font-semibold text-[#4B5161]">
                    Full name
                  </label>
                  <input
                    id="signup-name"
                    type="text"
                    autoComplete="name"
                    value={fullName}
                    onChange={(e) => {
                      setFullName(e.target.value);
                      if (error) setError(null);
                    }}
                    placeholder="Jordan Taylor"
                    className="mt-1 w-full border-b border-[#C6CBD7] bg-transparent pb-2 text-[14.5px] text-[#14171F] placeholder:text-[#9AA0AE] focus:border-[#6246EA] focus:outline-none"
                  />
                </div>

                <div>
                  <label htmlFor="signup-email" className="block text-[12px] font-semibold text-[#4B5161]">
                    Email address
                  </label>
                  <input
                    id="signup-email"
                    type="email"
                    autoComplete="email"
                    value={email}
                    onChange={(e) => {
                      setEmail(e.target.value);
                      if (error) setError(null);
                    }}
                    placeholder="someone@example.com"
                    className="mt-1 w-full border-b border-[#C6CBD7] bg-transparent pb-2 text-[14.5px] text-[#14171F] placeholder:text-[#9AA0AE] focus:border-[#6246EA] focus:outline-none"
                  />
                </div>

                <div className="relative">
                  <label htmlFor="signup-password" className="block text-[12px] font-semibold text-[#4B5161]">
                    Password
                  </label>
                  <input
                    id="signup-password"
                    type={showPassword ? 'text' : 'password'}
                    autoComplete="new-password"
                    value={password}
                    onChange={(e) => {
                      setPassword(e.target.value);
                      if (error) setError(null);
                    }}
                    placeholder="At least 8 characters"
                    className="mt-1 w-full border-b border-[#C6CBD7] bg-transparent pb-2 pr-9 text-[14.5px] text-[#14171F] placeholder:text-[#9AA0AE] focus:border-[#6246EA] focus:outline-none"
                  />
                  <button
                    type="button"
                    onClick={() => setShowPassword((prev) => !prev)}
                    aria-label={showPassword ? 'Hide password' : 'Show password'}
                    className="absolute right-0 bottom-1.5 flex h-7 w-7 cursor-pointer items-center justify-center rounded-md text-[#7B8294] hover:text-[#111318]"
                  >
                    {showPassword ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
                  </button>
                </div>

                <div>
                  <label htmlFor="signup-confirm" className="block text-[12px] font-semibold text-[#4B5161]">
                    Confirm password
                  </label>
                  <input
                    id="signup-confirm"
                    type={showPassword ? 'text' : 'password'}
                    autoComplete="new-password"
                    value={confirmPassword}
                    onChange={(e) => {
                      setConfirmPassword(e.target.value);
                      if (error) setError(null);
                    }}
                    placeholder="Re-enter password"
                    className="mt-1 w-full border-b border-[#C6CBD7] bg-transparent pb-2 text-[14.5px] text-[#14171F] placeholder:text-[#9AA0AE] focus:border-[#6246EA] focus:outline-none"
                  />
                </div>

                {error && (
                  <p className="text-[12.5px] font-medium text-[#DC2626]" role="alert">
                    {error}
                  </p>
                )}

                <div className="pt-2">
                  <button
                    type="submit"
                    disabled={isLoading}
                    className="flex h-[44px] w-full cursor-pointer items-center justify-center gap-2 rounded-[10px] bg-[#5B45F5] px-5 text-[14.5px] font-semibold text-white shadow-[0_2px_10px_rgba(91,69,245,0.28)] transition-all duration-150 hover:bg-[#4B35E5] active:scale-[0.99] disabled:opacity-75 whitespace-nowrap"
                  >
                    {isLoading ? (
                      <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                    ) : (
                      <>
                        <span>Create account</span>
                        <ChevronRight className="h-4 w-4" />
                      </>
                    )}
                  </button>
                </div>
              </form>
            </motion.div>
          )}

          {/* 5. FORGOT PASSWORD / EMAIL RECOVERY */}
          {view === 'forgot' && (
            <motion.div
              key="forgot"
              initial={{ opacity: 0, x: 14 }}
              animate={{ opacity: 1, x: 0 }}
              exit={{ opacity: 0, x: -14 }}
              transition={{ duration: 0.16, ease: [0.16, 1, 0.3, 1] }}
            >
              <button
                type="button"
                onClick={() => {
                  if (forgotStep === 'verify') {
                    setForgotStep('identify');
                    setError(null);
                  } else {
                    navigateTo('welcome');
                  }
                }}
                className="inline-flex cursor-pointer items-center gap-1.5 text-[13px] font-medium text-[#545A68] transition-colors hover:text-[#111318]"
              >
                <ArrowLeft className="h-3.5 w-3.5" />
                <span>{forgotStep === 'verify' ? 'Change email' : 'Back to Sign in'}</span>
              </button>

              <h2 className="mt-3 text-[24px] font-extrabold tracking-[-0.025em] text-[#111318]">
                Reset password
              </h2>

              {forgotStep === 'identify' ? (
                <form onSubmit={handleForgotContinue} className="mt-4" noValidate>
                  <p className="text-[13.5px] text-[#606573]">
                    Enter your email address and we&apos;ll send a 6-digit verification code to reset your password.
                  </p>

                  <div className="mt-4">
                    <label htmlFor="forgot-email" className="block text-[12px] font-semibold text-[#4B5161]">
                      Email address
                    </label>
                    <input
                      id="forgot-email"
                      type="email"
                      autoComplete="email"
                      value={email}
                      onChange={(e) => {
                        setEmail(e.target.value);
                        if (error) setError(null);
                      }}
                      placeholder="someone@example.com"
                      className="mt-1 w-full border-b border-[#C6CBD7] bg-transparent pb-2 text-[14.5px] text-[#14171F] placeholder:text-[#9AA0AE] focus:border-[#6246EA] focus:outline-none"
                    />
                  </div>

                  {error && (
                    <p className="mt-2.5 text-[12.5px] font-medium text-[#DC2626]" role="alert">
                      {error}
                    </p>
                  )}

                  <button
                    type="submit"
                    className="mt-5 flex h-[44px] w-full cursor-pointer items-center justify-center rounded-[10px] bg-[#5B45F5] px-5 text-[14px] font-semibold text-white shadow-[0_2px_10px_rgba(91,69,245,0.28)] transition-all duration-150 hover:bg-[#4B35E5]"
                  >
                    Send verification code
                  </button>
                </form>
              ) : (
                <form onSubmit={handleForgotResetSubmit} className="mt-4 space-y-4" noValidate>
                  <p className="text-[13px] text-[#606573]">
                    Enter the 6-digit recovery code sent to {email}.
                  </p>

                  <OtpInput
                    value={otpCode}
                    onChange={(val) => {
                      setOtpCode(val);
                      if (error) setError(null);
                    }}
                    disabled={isLoading}
                    error={Boolean(error)}
                  />

                  <div className="relative">
                    <label htmlFor="new-password" className="block text-[12px] font-semibold text-[#4B5161]">
                      New password
                    </label>
                    <input
                      id="new-password"
                      type={showPassword ? 'text' : 'password'}
                      autoComplete="new-password"
                      value={newPassword}
                      onChange={(e) => {
                        setNewPassword(e.target.value);
                        if (error) setError(null);
                      }}
                      placeholder="At least 8 characters"
                      className="mt-1 w-full border-b border-[#C6CBD7] bg-transparent pb-2 pr-9 text-[14.5px] text-[#14171F] placeholder:text-[#9AA0AE] focus:border-[#6246EA] focus:outline-none"
                    />
                    <button
                      type="button"
                      onClick={() => setShowPassword((prev) => !prev)}
                      aria-label={showPassword ? 'Hide password' : 'Show password'}
                      className="absolute right-0 bottom-1.5 flex h-7 w-7 cursor-pointer items-center justify-center rounded-md text-[#7B8294] hover:text-[#111318]"
                    >
                      {showPassword ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
                    </button>
                  </div>

                  {error && (
                    <p className="text-[12.5px] font-medium text-[#DC2626]" role="alert">
                      {error}
                    </p>
                  )}

                  <button
                    type="submit"
                    disabled={isLoading}
                    className="flex h-[44px] w-full cursor-pointer items-center justify-center rounded-[10px] bg-[#5B45F5] px-5 text-[14px] font-semibold text-white shadow-[0_2px_10px_rgba(91,69,245,0.28)] transition-all duration-150 hover:bg-[#4B35E5] disabled:opacity-65"
                  >
                    {isLoading ? (
                      <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                    ) : (
                      'Update password'
                    )}
                  </button>
                </form>
              )}
            </motion.div>
          )}
        </AnimatePresence>
      </section>

      {/* Separate Secondary White Bar — Sign-in options */}
      <button
        type="button"
        onClick={() => navigateTo(isOnPrimarySignIn ? 'options' : 'welcome')}
        className="group flex w-full cursor-pointer items-center justify-between rounded-[14px] bg-white px-6 py-[17px] text-left shadow-[0_18px_42px_-12px_rgba(6,2,18,0.54)] transition-all duration-150 hover:bg-[#FAF9FF] active:scale-[0.995] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF] focus-visible:ring-offset-2 focus-visible:ring-offset-[#180D2B]"
      >
        <span className="flex items-center gap-3.5">
          <KeyRound
            className="h-[19px] w-[19px] shrink-0 text-[#494E5C] transition-colors group-hover:text-[#5B45F5]"
            strokeWidth={1.85}
            aria-hidden="true"
          />
          <span className="text-[14.5px] font-medium text-[#2A2E39]">
            {isOnPrimarySignIn ? 'Sign-in options' : 'Back to Welcome sign-in'}
          </span>
        </span>
        <ChevronRight
          className="h-4 w-4 shrink-0 text-[#8F96A8] transition-transform duration-150 group-hover:translate-x-0.5 group-hover:text-[#5B45F5]"
          aria-hidden="true"
        />
      </button>

      {/* Quiet privacy guarantee caption below the card stack */}
      <div className="mt-0.5 flex items-center justify-center gap-2 text-[12.5px] text-[#A89FC0]">
        <PrivacyShieldIcon className="h-[17px] w-[17px] shrink-0" />
        <span>We never post anything on your behalf.</span>
      </div>
    </div>
  );
}
