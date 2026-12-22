import { send } from './client';

/**
 * Stops the alert emails for the user the token was made for. No session is needed: the signed token from the email
 * link is the proof. Throws an Error with a message to show, for example for a link that is not valid.
 */
export async function unsubscribe(token: string): Promise<void> {
  await send(`/api/unsubscribe?token=${encodeURIComponent(token)}`);
}

export const LEAVE_REASONS = [
  { id: 'found_job', label: 'I found a job' },
  { id: 'too_many_emails', label: 'Too many emails' },
  { id: 'jobs_do_not_fit', label: 'The jobs do not fit me' },
  { id: 'other_site', label: 'I use another site' },
  { id: 'other', label: 'Something else' },
] as const;

export type LeaveReason = (typeof LEAVE_REASONS)[number]['id'];

/** After unsubscribing: why the user left, if they want to say. Both parts are optional. */
export async function sendLeaveReason(token: string, reason: LeaveReason | null, note: string): Promise<void> {
  await send(`/api/unsubscribe/reason?token=${encodeURIComponent(token)}`, { body: { reason, note } });
}

/** Turns the alert emails back on, from the same page. */
export async function undoUnsubscribe(token: string): Promise<void> {
  await send(`/api/unsubscribe/undo?token=${encodeURIComponent(token)}`);
}
