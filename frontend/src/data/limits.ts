import { useSyncExternalStore } from 'react';

/**
 * How much a user may enter in the profile. The admins change these on the Limits tab and the API enforces them;
 * every dashboard answer carries the current values, so the forms show the same numbers.
 */
export interface ProfileLimits {
  /** Fewest top skills. */
  skillsMin: number;
  /** Most top skills. */
  skillsMax: number;
  /** Most preferred cities. */
  locationsMax: number;
  /** Most dream companies. */
  dreamCompaniesMax: number;
}

/** Used before the first dashboard answer, and the same as the API's defaults. */
export const DEFAULT_PROFILE_LIMITS: ProfileLimits = {
  skillsMin: 3,
  skillsMax: 6,
  locationsMax: 2,
  dreamCompaniesMax: 20,
};

let current = DEFAULT_PROFILE_LIMITS;
const listeners = new Set<() => void>();

/** Takes the limits from a dashboard answer. Called by `readDashboard`, so the forms follow the admins' changes. */
export function setProfileLimits(limits: ProfileLimits | undefined): void {
  if (!limits) return;
  if (Object.keys(DEFAULT_PROFILE_LIMITS).every((key) => limits[key as keyof ProfileLimits] === current[key as keyof ProfileLimits])) {
    return;
  }
  current = { ...DEFAULT_PROFILE_LIMITS, ...limits };
  listeners.forEach((listener) => listener());
}

/** The profile limits, kept up to date with the admins' settings. */
export function useProfileLimits(): ProfileLimits {
  return useSyncExternalStore(
    (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    () => current
  );
}

/** For tests: back to the values used before any dashboard answer. */
export function resetProfileLimits(): void {
  current = DEFAULT_PROFILE_LIMITS;
  listeners.forEach((listener) => listener());
}
