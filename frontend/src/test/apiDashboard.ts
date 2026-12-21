/** Answers of the API for tests, as JSON. See `Dashboard.cs`. */

export const API_USER = {
  id: '1',
  email: 'user@example.com',
  fullName: 'Asha Rao',
  avatarUrl: null,
  plan: 'free',
  role: 'user',
  onboardingCompleted: false,
};

/** A user who has not started onboarding, with the given changes. */
export function apiDashboard(changes: Record<string, unknown> = {}) {
  return {
    user: API_USER,
    profile: null,
    preferences: null,
    skills: null,
    alertsEnabled: true,
    roles: ['Backend Engineer', 'Full Stack Engineer', 'Data Engineer'],
    jobs: [],
    hasMoreJobs: false,
    otherJobs: [],
    hasMoreOtherJobs: false,
    recentAlerts: [],
    billing: { availablePlans: [], subscription: null },
    ...changes,
  };
}

export function apiJob(changes: Record<string, unknown> = {}) {
  return {
    id: 1,
    title: 'Backend Engineer',
    company: 'Acme Cloud',
    companyType: 'product',
    location: 'Pune, India',
    workMode: 'remote',
    url: 'https://example.com/jobs/1',
    summary: 'Build APIs.',
    postedAt: new Date().toISOString(),
    matches: true,
    saved: false,
    applied: false,
    ...changes,
  };
}
