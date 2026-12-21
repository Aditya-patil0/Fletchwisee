import React, { useState } from 'react';
import { Copy, Eye, EyeOff } from 'lucide-react';
import { readKeys, sendKeyCode, type ReadableKey } from '../api/admin';
import { errorMessage } from '../api/client';
import { getAdminStyles, type Theme } from '../lib/theme';

interface AdminKeyAccessProps {
  theme: Theme;
  shown: ReadableKey[] | null;
  describe: (key: ReadableKey) => string;
  onShow: (keys: ReadableKey[]) => void;
  onHide: () => void;
  onNotify: (message: string) => void;
}

export function AdminKeyAccess({ theme, shown, describe, onShow, onHide, onNotify }: AdminKeyAccessProps) {
  const { mutedText, button, input, errorText } = getAdminStyles(theme);
  const [sentTo, setSentTo] = useState<string | null>(null);
  const [code, setCode] = useState('');
  const [busy, setBusy] = useState<'send' | 'show' | null>(null);
  const [error, setError] = useState<string | null>(null);

  const small = `inline-flex h-[30px] cursor-pointer items-center gap-1.5 rounded-[8px] border px-3 text-[12px] font-semibold disabled:cursor-default disabled:opacity-50 ${button}`;
  const digits = code.replace(/\s/g, '');
  const isCode = /^\d{6}$/.test(digits);
  const isWaiting = sentTo !== null && !shown;

  const run = async (kind: NonNullable<typeof busy>, request: () => Promise<void>) => {
    if (busy) return;
    setBusy(kind);
    setError(null);
    try {
      await request();
    } catch (reason) {
      setError(errorMessage(reason));
    }
    setBusy(null);
  };

  const sendCode = () =>
    run('send', async () => {
      setSentTo((await sendKeyCode()).email);
      setCode('');
    });

  const show = (e: React.FormEvent) => {
    e.preventDefault();
    if (!isCode) return;
    void run('show', async () => {
      onShow(await readKeys(digits));
      setSentTo(null);
      setCode('');
    });
  };

  const copy = async (keys: ReadableKey[]) => {
    if (!keys.some((key) => key.appId || key.apiKey)) {
      onNotify('No key is saved yet.');
      return;
    }
    try {
      await navigator.clipboard.writeText(keys.map(describe).join('\n\n'));
      onNotify('The keys are copied.');
    } catch {
      onNotify('Could not copy. Select the keys in the cards instead.');
    }
  };

  return (
    <div role="group" aria-label="View and edit the keys" className="flex flex-wrap items-center gap-2">
      {error && (
        <p role="alert" className={`text-[12px] ${errorText}`}>
          {error}
        </p>
      )}
      {isWaiting && (
        <form onSubmit={show} noValidate autoComplete="off" className="flex flex-wrap items-center gap-2">
          <span className={`text-[12px] ${mutedText}`}>Sent to {sentTo}, works 10 minutes</span>
          <input
            autoFocus
            aria-label="Code from the email"
            inputMode="numeric"
            autoComplete="one-time-code"
            value={code}
            onChange={(e) => setCode(e.target.value)}
            placeholder="6-digit code"
            className={`h-[30px] w-[110px] rounded-[8px] border px-2.5 text-[12.5px] focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${input}`}
          />
          <button
            type="submit"
            disabled={!isCode || busy !== null}
            className="h-[30px] cursor-pointer rounded-[8px] bg-[#2563EB] px-3 text-[12px] font-semibold text-white hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-60"
          >
            {busy === 'show' ? 'Checking…' : 'Show keys'}
          </button>
          <button type="button" disabled={busy !== null} onClick={() => void sendCode()} className={small}>
            {busy === 'send' ? 'Sending…' : 'New code'}
          </button>
        </form>
      )}
      {!isWaiting && (
        <>
          {shown ? (
            <button type="button" onClick={onHide} title="They hide by themselves after 5 minutes" className={small}>
              <EyeOff aria-hidden="true" className="h-3.5 w-3.5" /> Hide keys
            </button>
          ) : (
            <button
              type="button"
              disabled={busy !== null}
              title="We email a code to your admin address first"
              onClick={() => void sendCode()}
              className={small}
            >
              <Eye aria-hidden="true" className="h-3.5 w-3.5" />
              {busy === 'send' ? 'Sending a code…' : 'View and edit keys'}
            </button>
          )}
          <button
            type="button"
            disabled={busy !== null}
            title={shown ? undefined : 'We email a code to your admin address first'}
            onClick={() => void (shown ? copy(shown) : sendCode())}
            className={small}
          >
            <Copy aria-hidden="true" className="h-3.5 w-3.5" /> Copy all keys
          </button>
        </>
      )}
    </div>
  );
}
