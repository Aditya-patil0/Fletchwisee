# Frontend

The React app in `frontend/`: what is built, how it is organised, and what is still mocked. System flows are in [flows.md](flows.md).

## Stack

| Part | Choice |
|---|---|
| Framework | React 19 + TypeScript, built with Vite |
| Styling | Tailwind CSS 4, through `@tailwindcss/vite`. There is no `tailwind.config` file; the theme is in `src/index.css` |
| Animation | `motion` |
| Icons | `lucide-react`, plus our own icons in `src/components/Icons.tsx` |
| Font | Plus Jakarta Sans, loaded from Google Fonts in `index.html` |
| Tests | Vitest + Testing Library, in jsdom |

## Screens

| Screen | Component | Status |
|---|---|---|
| Sign-in, sign-up, password reset | `AuthFlowCard` | Built, mock auth |
| Onboarding, user dashboard, admin dashboard | none yet | Planned, one PR per screen |

There is no router yet. `App.tsx` shows the sign-in screen, and a successful sign-in only shows a confirmation message.

## Layout

```
frontend/
  index.html                 page title, meta tags, font, #root
  src/
    main.tsx                 mounts <App /> into #root
    App.tsx                  page shell: side panel, background, notifications, legal dialog
    index.css                Tailwind import, theme, background animations
    lib/accounts.ts          MOCK account store (localStorage)
    components/
      AuthFlowCard.tsx       sign-in, sign-up and password reset
      OtpInput.tsx           6-digit code input
      LegalModal.tsx         Terms and Privacy dialog
      BackgroundRings.tsx    animated backgrounds
      Icons.tsx              logo and feature icons
```

`src/api`, `src/auth` and `src/pages` are empty placeholders.

## Sign-in steps

`AuthFlowCard` holds the current step in its `view` state.

| View | Purpose | Validation |
|---|---|---|
| `welcome` | Enter an email, or continue with Google | Email is required and well formed |
| `password` | Enter the password | At least 6 characters; must match if the account already exists |
| `options` | Choose another way to sign in | none |
| `signup` | Create an account | Name is required, valid email, password of at least 8 characters, passwords match |
| `forgot` | Enter the email, then the 6-digit code and a new password | Code must match, new password of at least 8 characters |

On success it calls `onAuthenticated({ email, name, method })`.

## Mocked parts: replace before any deployment

Nothing in the UI calls the API yet.

| Mock | What it does now | Replace with |
|---|---|---|
| Email and password | Any password is accepted for a new email. Accounts, **including plain-text passwords**, are saved in localStorage under `fletchwise_accounts_v1` | Remove it. The planned design is Google sign-in only, and `users` has no password column |
| Continue with Google | Never contacts Google. Uses the typed email, or a sample user | Google ID token sent to the API, which returns a JWT (see [flows.md](flows.md#sign-in-and-onboarding)) |
| Password reset | Creates the code in the browser and shows it on screen | Remove it together with passwords |

Use throwaway passwords when testing.

## Tests

Run `npm test` in `frontend/`. CI runs lint, tests and the build on every pull request.

| File | Covers |
|---|---|
| `src/App.test.tsx` | Sign-in screen content, email and password validation, signing in, the Terms dialog |
| `src/main.test.tsx` | The app mounts into the real `index.html`; page title and language |
