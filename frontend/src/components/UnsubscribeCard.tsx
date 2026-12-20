import { useEffect, useState } from 'react';
import { Loader2 } from 'lucide-react';
import { unsubscribe } from '../api/unsubscribe';
import { errorMessage } from '../api/client';

interface UnsubscribeCardProps {
  /** Leaves the page, to sign-in or to the user's own pages. */
  onDone: () => void;
}

/**
 * The page behind the unsubscribe link in every alert email. It asks for one click first, because mail scanners
 * open links on their own and must not unsubscribe anyone. Works without signing in.
 */
export function UnsubscribeCard({ onDone }: UnsubscribeCardProps) {
  const [token] = useState(() => new URLSearchParams(window.location.search).get('token') ?? '');
  const [state, setState] = useState<'ready' | 'busy' | 'done'>('ready');
  const [error, setError] = useState<string | null>(
    token ? null : 'This link is not complete. Please use the link in the email again.'
  );

  // The token stops someone's emails, so it should not stay in the address or the browser's history.
  useEffect(() => {
    window.history.replaceState(window.history.state, '', window.location.pathname);
  }, []);

  const handleUnsubscribe = async () => {
    setError(null);
    setState('busy');
    try {
      await unsubscribe(token);
      setState('done');
    } catch (reason) {
      setError(errorMessage(reason));
      setState('ready');
    }
  };

  const primary =
    'inline-flex h-[44px] w-full cursor-pointer items-center justify-center gap-2 rounded-[9px] bg-[#2563EB] text-[14px] font-semibold text-white transition-colors hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-70';
  const secondary =
    'h-[40px] w-full cursor-pointer rounded-[9px] border border-[#D8DCE6] text-[13.5px] font-semibold text-[#555C6E] hover:bg-[#F3F4F8]';

  return (
    <section
      aria-labelledby="unsubscribe-heading"
      className="w-full max-w-[446px] rounded-[18px] bg-white px-7 pt-9 pb-8 text-left shadow-[0_24px_60px_-14px_rgba(6,2,18,0.65)] sm:px-9"
    >
      <h2
        id="unsubscribe-heading"
        className="text-[26px] font-extrabold tracking-[-0.03em] text-[#111318]"
      >
        {state === 'done' ? 'You are unsubscribed' : 'Stop job alert emails?'}
      </h2>
      <p className="mt-2 text-[14px] leading-relaxed text-[#606573]">
        {state === 'done'
          ? 'We will not email you job alerts any more. To get them again, sign in and switch alerts on in the Alerts tab.'
          : 'You will get no more job alert emails from Fletchwisee. Your account and saved jobs stay.'}
      </p>
      {error && (
        <p role="alert" className="mt-4 text-[13px] font-medium text-[#DC2626]">
          {error}
        </p>
      )}
      <div className="mt-6 flex flex-col gap-2.5">
        {state !== 'done' && token && (
          <button
            type="button"
            onClick={() => void handleUnsubscribe()}
            disabled={state === 'busy'}
            className={primary}
          >
            {state === 'busy' && <Loader2 aria-hidden="true" className="h-4 w-4 animate-spin" />}
            Unsubscribe
          </button>
        )}
        <button type="button" onClick={onDone} className={secondary}>
          {state === 'done' ? 'Go to Fletchwisee' : 'Keep getting alerts'}
        </button>
      </div>
    </section>
  );
}
