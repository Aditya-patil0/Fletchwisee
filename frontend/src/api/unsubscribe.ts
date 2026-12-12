import { send } from './client';

/**
 * Stops the alert emails for the user the token was made for. No session is needed: the signed token from the email
 * link is the proof. Throws an Error with a message to show, for example for a link that is not valid.
 */
export async function unsubscribe(token: string): Promise<void> {
  await send(`/api/unsubscribe?token=${encodeURIComponent(token)}`);
}
