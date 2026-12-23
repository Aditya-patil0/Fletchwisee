import { useEffect, useState } from 'react';
import { Loader2 } from 'lucide-react';
import {
  LEAVE_REASONS,
  sendLeaveReason,
  undoUnsubscribe,
  unsubscribe,
  type LeaveReason,
} from '../api/unsubscribe';
import { errorMessage } from '../api/client';

interface UnsubscribeCardProps {
  /** Leaves the page, to sign-in or to the user's own pages. */
  onDone: () => void;
}

type Step = 'ask' | 'unsubscribed' | 'thanks' | 'back';

/**
 * The page behind the unsubscribe link in every alert email. It asks for one click first, because mail scanners
 * open links on their own and must not unsubscribe anyone. Then it asks, optionally, why the user left, and offers
 * to turn the alerts back on. Works without signing in.
 */
export function UnsubscribeCard({ onDone }: UnsubscribeCardProps) {
  const [token] = useState(() => new URLSearchParams(window.location.search).get('token') ?? '');
  const [step, setStep] = useState<Step>('ask');
  const [busy, setBusy] = useState(false);
  const [reason, setReason] = useState<LeaveReason | null>(null);
  const [note, setNote] = useState('');
  const [error, setError] = useState<string | null>(
    token ? null : 'This link is not complete. Please use the link in the email again.'
  );

  // The token stops someone's emails, so it should not stay in the address or the browser's history.
  useEffect(() => {
    window.history.replaceState(window.history.state, '', window.location.pathname);
  }, []);

  const run = async (action: () => Promise<void>, next: Step) => {
    setError(null);
    setBusy(true);
    try {
      await action();
      setStep(next);
    } catch (reason) {
      setError(errorMessage(reason));
    } finally {
      setBusy(false);
    }
  };

  const primary =
    'inline-flex h-[44px] w-full cursor-pointer items-center justify-center gap-2 rounded-[9px] bg-[#2563EB] text-[14px] font-semibold text-white transition-colors hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-70';
  const secondary =
    'h-[40px] w-full cursor-pointer rounded-[9px] border border-[#D8DCE6] text-[13.5px] font-semibold text-[#555C6E] hover:bg-[#F3F4F8] disabled:cursor-default disabled:opacity-70';

  const title = {
    ask: 'Stop job alert emails?',
    unsubscribed: 'You are unsubscribed',
    thanks: 'Thank you for telling us',
    back: 'Your alerts are on again',
  }[step];
  const text = {
    ask: 'You will get no more job alert emails from Fletchwisee. Your account and saved jobs stay.',
    unsubscribed: 'We will not email you job alerts any more. If you have a moment, tell us why. It helps us do better.',
    thanks: 'We read every answer. To get alerts again, sign in and switch them on in the Alerts tab.',
    back: 'You will get your job alerts again from the next alert time.',
  }[step];

  return (
    <section
      aria-labelledby="unsubscribe-heading"
      className="w-full max-w-[446px] rounded-[18px] bg-white px-7 pt-9 pb-8 text-left shadow-[0_24px_60px_-14px_rgba(6,2,18,0.65)] sm:px-9"
    >
      <h2
        id="unsubscribe-heading"
        className="text-[26px] font-extrabold tracking-[-0.03em] text-[#111318]"
      >
        {title}
      </h2>
      <p className="mt-2 text-[14px] leading-relaxed text-[#606573]">{text}</p>

      {step === 'unsubscribed' && (
        <form
          className="mt-5"
          onSubmit={(e) => {
            e.preventDefault();
            void run(() => sendLeaveReason(token, reason, note), 'thanks');
          }}
        >
          <fieldset>
            <legend className="text-[13.5px] font-bold text-[#111318]">Why are you leaving? (optional)</legend>
            <div className="mt-2.5 flex flex-col gap-1.5">
              {LEAVE_REASONS.map(({ id, label }) => (
                <label
                  key={id}
                  className={`flex cursor-pointer items-center gap-2.5 rounded-[9px] border px-3 py-2.5 text-[13.5px] ${
                    reason === id ? 'border-[#2563EB] bg-[#EFF4FF] text-[#111318]' : 'border-[#E2E5EC] text-[#3B4050]'
                  }`}
                >
                  <input
                    type="radio"
                    name="leave-reason"
                    value={id}
                    checked={reason === id}
                    onChange={() => setReason(id)}
                    className="h-4 w-4 accent-[#2563EB]"
                  />
                  {label}
                </label>
              ))}
            </div>
          </fieldset>
          <label className="mt-3.5 block text-[13px] font-semibold text-[#3B4050]">
            Anything else?
            <textarea
              value={note}
              maxLength={500}
              rows={3}
              onChange={(e) => setNote(e.target.value)}
              className="mt-1.5 block w-full resize-none rounded-[9px] border border-[#D8DCE6] px-3 py-2 text-[13.5px] font-normal text-[#111318] focus:border-[#2563EB] focus:outline-none"
            />
          </label>
          {error && (
            <p role="alert" className="mt-3 text-[13px] font-medium text-[#DC2626]">
              {error}
            </p>
          )}
          <div className="mt-4 flex flex-col gap-2.5">
            <button type="submit" disabled={busy || (!reason && !note.trim())} className={primary}>
              {busy && <Loader2 aria-hidden="true" className="h-4 w-4 animate-spin" />}
              Send
            </button>
            <button
              type="button"
              disabled={busy}
              onClick={() => void run(() => undoUnsubscribe(token), 'back')}
              className={secondary}
            >
              Turn alerts back on
            </button>
            <button
              type="button"
              onClick={onDone}
              className="cursor-pointer self-center py-1 text-[13px] font-semibold text-[#555C6E] hover:underline"
            >
              Go to Fletchwisee
            </button>
          </div>
        </form>
      )}

      {step !== 'unsubscribed' && error && (
        <p role="alert" className="mt-4 text-[13px] font-medium text-[#DC2626]">
          {error}
        </p>
      )}
      {step !== 'unsubscribed' && (
        <div className="mt-6 flex flex-col gap-2.5">
          {step === 'ask' && token && (
            <button
              type="button"
              onClick={() => void run(() => unsubscribe(token), 'unsubscribed')}
              disabled={busy}
              className={primary}
            >
              {busy && <Loader2 aria-hidden="true" className="h-4 w-4 animate-spin" />}
              Unsubscribe
            </button>
          )}
          <button type="button" onClick={onDone} className={secondary}>
            {step === 'ask' ? 'Keep getting alerts' : 'Go to Fletchwisee'}
          </button>
        </div>
      )}
    </section>
  );
}
