/**
 * Features that can be switched on or off without changing code.
 * Vite reads the settings at build time, so a change needs a new build (or a restart of `npm run dev`).
 */

/** Resume upload, its dashboard tab, and the texts that mention it. Off unless the setting is "true". */
export function isResumeEnabled(): boolean {
  return import.meta.env.VITE_RESUME_ENABLED === 'true';
}
