const TIMEOUT_MS = 15_000;

// Problems the API explains in a way we can show to the user.
// 502 is ours when Razorpay cannot be reached; a 502 page from nginx has no title, so it gets the general message.
const EXPLAINED_STATUSES = [400, 401, 403, 404, 409, 429, 502, 503];

/** Calls the API. Throws an Error with a message to show to the user. */
export async function send(
  url: string,
  {
    method = 'POST',
    body,
    timeout = TIMEOUT_MS,
  }: { method?: string; body?: object; timeout?: number } = {}
): Promise<Response> {
  let response: Response;
  try {
    response = await fetch(url, {
      method,
      headers: body && { 'Content-Type': 'application/json' },
      body: body && JSON.stringify(body),
      signal: AbortSignal.timeout(timeout),
    });
  } catch {
    throw new Error('Could not reach Fletchwisee. Check your connection and try again.');
  }
  if (response.ok) return response;

  const problem = (await response.json().catch(() => null)) as {
    title?: string;
    errors?: object;
  } | null;
  // With `errors` it is a message for developers, about the form of the request.
  if (EXPLAINED_STATUSES.includes(response.status) && problem?.title && !problem.errors) {
    throw new Error(problem.title);
  }
  throw new Error(
    response.status === 401
      ? 'Your session has ended. Reload the page to sign in again.'
      : 'Something went wrong. Please try again.'
  );
}

/** The message of an error thrown by `send`. */
export function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.';
}
