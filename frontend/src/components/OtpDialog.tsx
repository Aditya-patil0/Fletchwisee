import { useEffect, useRef, useState } from 'react';
import { errorMessage } from '../api/client';
import { sendOtp, verifyOtp, type OtpPurpose, type OtpSent } from '../api/otp';
import { Dialog } from './Dialog';

/** Seconds before another code can be asked for. The same as the API's `Otp:PauseSeconds`. */
const RESEND_AFTER = 60;

interface OtpDialogProps {
  purpose: OtpPurpose;
  /** What the code is for, for example "Disable this user". */
  title: string;
  onVerified: () => void;
  onCancel: () => void;
}

/**
 * Asks the API to email a code as soon as it opens, then checks what the user types. The answer is true or false;
 * the dialog closes with `onVerified` on true. The server keeps the flag, so this only collects the code.
 */
export function OtpDialog({ purpose, title, onVerified, onCancel }: OtpDialogProps) {
  const [sent, setSent] = useState<OtpSent | null>(null);
  const [code, setCode] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(true);
  const [wait, setWait] = useState(0);
  const started = useRef(false);

  const request = async () => {
    setBusy(true);
    setError(null);
    setCode('');
    try {
      setSent(await sendOtp(purpose));
      setWait(RESEND_AFTER);
    } catch (reason) {
      setError(errorMessage(reason));
    }
    setBusy(false);
  };

  useEffect(() => {
    // React's strict mode runs effects twice in development; one email is enough.
    if (started.current) return;
    started.current = true;
    void request();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    if (wait <= 0) return;
    const timer = setTimeout(() => setWait((seconds) => seconds - 1), 1000);
    return () => clearTimeout(timer);
  }, [wait]);

  const check = async (event: React.FormEvent) => {
    event.preventDefault();
    if (!sent) return;
    setBusy(true);
    setError(null);
    try {
      const answer = await verifyOtp(sent.challengeId, code);
      if (answer.verified) {
        onVerified();
        return;
      }
      setError(
        answer.attemptsLeft > 0
          ? `That code is not right. ${answer.attemptsLeft} ${answer.attemptsLeft === 1 ? 'try' : 'tries'} left.`
          : 'That code is not right, and it was the last try. Ask for a new one.'
      );
      setCode('');
    } catch (reason) {
      setError(errorMessage(reason));
    }
    setBusy(false);
  };

  return (
    <Dialog labelledBy="otp-heading" onClose={onCancel} dismissible={false} className="max-w-[420px] p-6">
      <h2 id="otp-heading" className="text-[17px] font-bold">
        Confirm: {title}
      </h2>
      <p className="mt-2 text-[13px] text-[#5E5878]">
        {sent
          ? `We emailed a 6-digit code to ${sent.email}. It works for ${Math.round(sent.expiresInSeconds / 60)} minutes.`
          : 'Sending a code to your email…'}
      </p>
      <form onSubmit={(event) => void check(event)} className="mt-4">
        <label htmlFor="otp-code" className="text-[12.5px] font-semibold text-[#1F1A33]">
          Code
        </label>
        <input
          id="otp-code"
          inputMode="numeric"
          autoComplete="one-time-code"
          maxLength={7}
          value={code}
          disabled={!sent}
          onChange={(event) => setCode(event.target.value.replace(/[^\d ]/g, ''))}
          className="mt-1 h-10 w-full rounded-[9px] border border-[#D9D4EC] px-3 text-[16px] tracking-[0.3em] disabled:opacity-60"
        />
        {error && (
          <p role="alert" className="mt-3 text-[12.5px] font-medium break-words text-[#DC2626]">
            {error}
          </p>
        )}
        <div className="mt-5 flex flex-wrap justify-end gap-2">
          <button
            type="button"
            disabled={busy || wait > 0}
            onClick={() => void request()}
            className="h-9 cursor-pointer rounded-[9px] border border-[#D9D4EC] px-4 text-[13px] font-semibold text-[#1F1A33] hover:bg-[#F3F0FB] disabled:cursor-default disabled:opacity-60"
          >
            {wait > 0 ? `Send again in ${wait}s` : 'Send again'}
          </button>
          <button
            type="button"
            onClick={onCancel}
            className="h-9 cursor-pointer rounded-[9px] border border-[#D9D4EC] px-4 text-[13px] font-semibold text-[#1F1A33] hover:bg-[#F3F0FB]"
          >
            Cancel
          </button>
          <button
            type="submit"
            disabled={busy || code.replace(/ /g, '').length !== 6}
            className="h-9 cursor-pointer rounded-[9px] bg-[#2563EB] px-4 text-[13px] font-semibold text-white hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-60"
          >
            Confirm
          </button>
        </div>
      </form>
    </Dialog>
  );
}
