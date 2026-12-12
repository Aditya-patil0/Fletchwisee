import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import App from './App.tsx'
import './index.css'

// Earlier versions kept passwords and phone numbers here. Remove this once every tester has reloaded.
try {
  window.localStorage.removeItem('fletchwise_accounts_v1')
  window.localStorage.removeItem('fletchwise_onboarding_v4')
  // From when password sign-in existed: whether the user said "Not now" to setting a password.
  window.localStorage.removeItem('fletchwise_password_skipped_v1')
} catch {
  // Storage is blocked, so there is nothing to remove.
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
