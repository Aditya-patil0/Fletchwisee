interface AppleIdentityResponse {
  authorization: {
    id_token: string;
  };
  user?: {
    name?: {
      firstName?: string;
      lastName?: string;
    };
  };
}

interface AppleIdentity {
  auth: {
    init(config: {
      clientId: string;
      scope: string;
      redirectURI: string;
      usePopup: boolean;
    }): void;
    signIn(): Promise<AppleIdentityResponse>;
  };
}

declare global {
  interface Window {
    AppleID?: AppleIdentity;
  }
}

const SCRIPT_URL = 'https://appleid.cdn-apple.com/appleauth/static/jsapi/appleid/1/en_US/appleid.auth.js';
const CLIENT_ID: string = import.meta.env.VITE_APPLE_CLIENT_ID ?? '';

export const isAppleConfigured =
  CLIENT_ID !== '' &&
  !CLIENT_ID.startsWith('dummy-') &&
  !CLIENT_ID.startsWith('com.yourcompany.');

let loading: Promise<AppleIdentity> | null = null;

export function signInWithApple(): Promise<{ identityToken: string; name: string | null }> {
  if (!isAppleConfigured) return Promise.reject(new Error('Apple sign-in is not set up yet.'));

  loading ??= new Promise((resolve, reject) => {
    const fail = () => {
      script.remove();
      loading = null;
      reject(new Error('Could not load Apple sign-in.'));
    };
    const script = document.createElement('script');
    script.src = SCRIPT_URL;
    script.async = true;
    script.onload = () => {
      const apple = window.AppleID;
      if (!apple) return fail();
      apple.auth.init({
        clientId: CLIENT_ID,
        scope: 'name email',
        redirectURI: window.location.origin,
        usePopup: true,
      });
      resolve(apple);
    };
    script.onerror = fail;
    document.head.append(script);
  });

  return loading.then(async (apple) => {
    const response = await apple.auth.signIn();
    const userName = response.user?.name;
    const name = [userName?.firstName, userName?.lastName].filter(Boolean).join(' ') || null;
    return { identityToken: response.authorization.id_token, name };
  });
}
