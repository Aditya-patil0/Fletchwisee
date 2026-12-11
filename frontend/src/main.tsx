import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import App from './App.tsx'
import './index.css'

// The old mock login saved plain-text passwords here. Remove this line once every tester has reloaded.
try {
  window.localStorage.removeItem('fletchwise_accounts_v1')
} catch {
  // Storage is blocked, so there is nothing to remove.
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
