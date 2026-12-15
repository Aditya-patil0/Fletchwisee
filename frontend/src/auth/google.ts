/**
 * Google Identity Services: loads Google's script and draws its sign-in button.
 * https://developers.google.com/identity/gsi/web/reference/js-reference
 */
interface GoogleIdentity {
  initialize(config: {
    client_id: string;
    callback: (response: { credential: string }) => void;
  }): void;
  renderButton(parent: HTMLElement, options: Record<string, string | number>): void;
}

const SCRIPT_URL = 'https://accounts.google.com/gsi/client';
// Public, not a secret. Must be the same id as Google__ClientId in the API.
const CLIENT_ID: string = import.meta.env.VITE_GOOGLE_CLIENT_ID ?? '';

/** False when the id is missing or still the dummy one from .env.example. */
export const isGoogleConfigured =
  CLIENT_ID.endsWith('.apps.googleusercontent.com') && !CLIENT_ID.startsWith('dummy-');

let loading: Promise<GoogleIdentity> | null = null;
// Google takes its callback only once, so it calls whichever handler is current.
let currentHandler: (credential: string) => void = () => {};

function loadGoogle(): Promise<GoogleIdentity> {
  loading ??= new Promise((resolve, reject) => {
    const fail = () => {
      script.remove();
      loading = null; // allow another try
      reject(new Error('Could not load Google sign-in.'));
    };
    const script = document.createElement('script');
    script.src = SCRIPT_URL;
    script.async = true;
    script.onerror = fail;
    script.onload = () => {
      const google = (window as { google?: { accounts?: { id?: GoogleIdentity } } }).google?.accounts
        ?.id;
      if (!google) return fail();
      google.initialize({
        client_id: CLIENT_ID,
        callback: (response) => currentHandler(response.credential),
      });
      resolve(google);
    };
    document.head.append(script);
  });
  return loading;
}

/**
 * Draws Google's button inside `container`. `onCredential` gets the ID token after the user signs in.
 * Google does not give an ID token to a button of our own, so its look can only be changed a little.
 */
export async function renderGoogleButton(
  container: HTMLElement,
  onCredential: (credential: string) => void
): Promise<void> {
  currentHandler = onCredential;
  const google = await loadGoogle();
  container.replaceChildren();
  google.renderButton(container, {
    type: 'standard',
    theme: 'outline',
    size: 'large',
    text: 'continue_with',
    logo_alignment: 'center',
    width: 400,
    height: 48,
  });
}

/** Opens Google's official prompt from the visible custom-styled button. */
export function clickGoogleButton(container: HTMLElement): void {
  const button = container.querySelector<HTMLElement>('div[role="button"], iframe');
  button?.click();
}
