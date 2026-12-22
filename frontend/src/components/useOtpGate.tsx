import { useCallback, useRef, useState } from 'react';
import { otpStatus, type OtpPurpose } from '../api/otp';
import { OtpDialog } from './OtpDialog';

interface Asking {
  purpose: OtpPurpose;
  title: string;
}

/**
 * The one place the app asks for an emailed code. `require(purpose, title)` resolves true when the purpose is
 * unlocked (it already was, or the user just entered a right code) and false when the user cancels, so a caller
 * writes `if (!(await otp.require(OTP.userDisable, 'Disable this user'))) return;`. Render `dialog` once.
 * The server checks the flag again on the action itself, so skipping this only gets the 403 `otp_required`.
 */
export function useOtpGate() {
  const [asking, setAsking] = useState<Asking | null>(null);
  const answer = useRef<((unlocked: boolean) => void) | null>(null);

  const finish = useCallback((unlocked: boolean) => {
    setAsking(null);
    answer.current?.(unlocked);
    answer.current = null;
  }, []);

  const require = useCallback(async (purpose: OtpPurpose, title: string): Promise<boolean> => {
    if ((await otpStatus(purpose)).verified) return true;
    return new Promise<boolean>((resolve) => {
      answer.current = resolve;
      setAsking({ purpose, title });
    });
  }, []);

  const dialog = asking && (
    <OtpDialog
      purpose={asking.purpose}
      title={asking.title}
      onVerified={() => finish(true)}
      onCancel={() => finish(false)}
    />
  );

  return { require, dialog };
}
