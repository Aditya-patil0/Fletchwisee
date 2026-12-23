import { send } from './client';

/**
 * Everything that can ask for an emailed code. The same names as `OtpPurposes` in the API, which is the list the server
 * checks. To add one: add it there and here, then wrap the action with `useOtpGate().require(OTP.yourPurpose, …)`.
 */
export const OTP = {
  adminGrant: 'admin_grant',
  adminRemove: 'admin_remove',
  userDisable: 'user_disable',
  usersExport: 'users_export',
} as const;

export type OtpPurpose = (typeof OTP)[keyof typeof OTP];

/** The `code` the API gives when an action needs a confirmation code first. */
export const OTP_REQUIRED = 'otp_required';

export interface OtpSent {
  challengeId: string;
  /** The address the code went to, with the middle hidden. */
  email: string;
  expiresInSeconds: number;
}

export interface OtpVerified {
  verified: boolean;
  attemptsLeft: number;
}

export interface OtpStatus {
  verified: boolean;
  validUntil: string | null;
}

/** Emails a code to the signed-in user. */
export async function sendOtp(purpose: OtpPurpose): Promise<OtpSent> {
  return (await send('/api/otp/send', { body: { purpose } })).json();
}

/** True or false for the code. A right one unlocks the purpose for a while. */
export async function verifyOtp(challengeId: string, code: string): Promise<OtpVerified> {
  return (await send('/api/otp/verify', { body: { challengeId, code } })).json();
}

/** Whether the purpose is unlocked now. */
export async function otpStatus(purpose: OtpPurpose): Promise<OtpStatus> {
  return (await send(`/api/otp/status?purpose=${purpose}`, { method: 'GET' })).json();
}
