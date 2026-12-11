import { useCallback, useMemo, useState } from 'react';
import { Bookmark, Search } from 'lucide-react';
import type { CurrentUser } from '../api/auth';
import { DASHBOARD_JOBS, type DashboardJob } from '../data/dashboardJobs';
import { isResumeEnabled } from '../lib/features';
import { filterJobs, hasActiveFilters, NO_FILTERS, type JobFilters } from '../lib/jobFilters';
import { dashboardPath, dashboardTabFromPath, navigate, usePath } from '../lib/navigation';
import { getProfileCompleteness } from '../lib/profileCompleteness';
import { getDashboardStyles, type Theme } from '../lib/theme';
import { RightCanvasRings } from './BackgroundRings';
import type { PlanId } from './ChoosePlanStep';
import { DashboardAlertsTab } from './DashboardAlertsTab';
import { DashboardPlanTab } from './DashboardPlanTab';
import { DashboardProfileTab } from './DashboardProfileTab';
import { DashboardResumeTab } from './DashboardResumeTab';
import { DashboardSidebar, type DashboardTab } from './DashboardSidebar';
import type { DetailsChanges } from './EditDetailsDialog';
import { JobCard } from './JobCard';
import { JobDetailsModal } from './JobDetailsModal';
import { JobFilterBar } from './JobFilterBar';
import type { JobPreferencesData } from './JobPreferencesStep';
import type { UserProfileData } from './PersonalDetailsCard';
import type { ResumeFileData, SkillsCompaniesData } from './SkillsCompaniesStep';

interface DashboardViewProps {
  theme: Theme;
  onToggleTheme: (next: Theme) => void;
  /** The user as the API knows them, or null for the sample user. */
  account: CurrentUser | null;
  onAccountChange: (account: CurrentUser) => void;
  profile: UserProfileData;
  jobPreferences: JobPreferencesData;
  skillsCompanies: SkillsCompaniesData;
  plan: PlanId;
  alertsEnabled: boolean;
  onResumeChange: (resume: ResumeFileData | null) => void;
  onAlertsEnabledChange: (enabled: boolean) => void;
  onDetailsChange: (changes: DetailsChanges) => void;
  onDeleteData: () => void;
  onLogout: () => void;
  onNotify: (message: string) => void;
}

const HOME_JOB_COUNT = 6;

// Tabs that list jobs, and so show the "Sample jobs" label.
const JOB_TABS: DashboardTab[] = ['home', 'jobs', 'saved'];

const RING_RADIUS = 38;
const RING_LENGTH = 2 * Math.PI * RING_RADIUS;

function getTimeGreeting(): string {
  const hour = new Date().getHours();
  if (hour < 12) return 'Good morning';
  if (hour < 17) return 'Good afternoon';
  return 'Good evening';
}

function toggleId(ids: string[], id: string): string[] {
  return ids.includes(id) ? ids.filter((other) => other !== id) : [...ids, id];
}

/**
 * User dashboard: home, all jobs, saved or applied jobs, resume, alerts, plan and profile.
 * The jobs are SAMPLE data. Saved and applied marks are kept in memory and lost on logout.
 */
export function DashboardView({
  theme,
  onToggleTheme,
  account,
  onAccountChange,
  profile,
  jobPreferences,
  skillsCompanies,
  plan,
  alertsEnabled,
  onResumeChange,
  onAlertsEnabledChange,
  onDetailsChange,
  onDeleteData,
  onLogout,
  onNotify,
}: DashboardViewProps) {
  const isLight = theme === 'light';
  const activeTab = dashboardTabFromPath(usePath());
  const setActiveTab = (tab: DashboardTab) => navigate(dashboardPath(tab));
  const [filters, setFilters] = useState<JobFilters>(NO_FILTERS);
  const [savedIds, setSavedIds] = useState<string[]>([]);
  const [appliedIds, setAppliedIds] = useState<string[]>([]);
  const [savedView, setSavedView] = useState<'saved' | 'applied'>('saved');
  const [openJob, setOpenJob] = useState<DashboardJob | null>(null);

  const filteredJobs = useMemo(() => filterJobs(DASHBOARD_JOBS, filters), [filters]);
  const trackedIds = savedView === 'saved' ? savedIds : appliedIds;
  const trackedJobs = DASHBOARD_JOBS.filter((job) => trackedIds.includes(job.id));

  const firstName = profile.fullName.trim().split(/\s+/)[0] || 'there';
  const completeness = getProfileCompleteness(profile, jobPreferences, skillsCompanies);

  const { panel, mutedText } = getDashboardStyles(theme);
  const showsJobs = JOB_TABS.includes(activeTab);

  const changeFilters = (changes: Partial<JobFilters>) =>
    setFilters((prev) => ({ ...prev, ...changes }));
  const closeJob = useCallback(() => setOpenJob(null), []);

  const toggleSaved = (job: DashboardJob) => setSavedIds((prev) => toggleId(prev, job.id));
  const toggleApplied = (job: DashboardJob) => {
    const wasApplied = appliedIds.includes(job.id);
    setAppliedIds((prev) => toggleId(prev, job.id));
    onNotify(
      wasApplied
        ? `${job.title} is no longer marked as applied.`
        : `${job.title} marked as applied.`
    );
  };

  const renderJobs = (jobs: DashboardJob[]) => (
    <div className="grid grid-cols-1 content-start gap-3.5 sm:grid-cols-2 lg:grid-cols-3">
      {jobs.map((job) => (
        <JobCard
          key={job.id}
          job={job}
          theme={theme}
          isSaved={savedIds.includes(job.id)}
          isApplied={appliedIds.includes(job.id)}
          onOpen={() => setOpenJob(job)}
          onToggleSaved={() => toggleSaved(job)}
          onToggleApplied={() => toggleApplied(job)}
        />
      ))}
    </div>
  );

  const noMatches = (
    <div
      className={`flex flex-col items-center justify-center rounded-[14px] border p-10 text-center ${panel}`}
    >
      <p className="text-[15px] font-bold">No jobs match these filters</p>
      <button
        type="button"
        onClick={() => setFilters(NO_FILTERS)}
        className="mt-3.5 h-9 cursor-pointer rounded-lg bg-[#2563EB] px-4 text-[12.5px] font-semibold text-white hover:bg-[#1D4ED8]"
      >
        Reset filters
      </button>
    </div>
  );

  const activity = [
    { label: 'Jobs matched', value: DASHBOARD_JOBS.length },
    { label: 'Applied', value: appliedIds.length },
    { label: 'Saved', value: savedIds.length },
  ];

  const isResumeMissing = isResumeEnabled() && !skillsCompanies.resume;
  let completenessHint = 'Some profile details are missing';
  if (completeness === 100) completenessHint = 'Your profile is complete';
  else if (isResumeMissing) completenessHint = 'Your resume is missing';

  return (
    <div
      className={`flex min-h-screen w-full flex-col transition-colors duration-150 lg:h-screen lg:flex-row lg:overflow-hidden ${
        isLight ? 'bg-[#F4F2FC] text-[#141122]' : 'bg-[#140B21] text-white'
      }`}
    >
      <DashboardSidebar
        activeTab={activeTab}
        onSelectTab={setActiveTab}
        theme={theme}
        onToggleTheme={onToggleTheme}
        plan={plan}
        fullName={profile.fullName}
        email={profile.email}
        photoDataUrl={profile.photoDataUrl}
        savedCount={savedIds.length}
        onLogout={onLogout}
      />

      <main
        className={`relative flex flex-1 flex-col overflow-y-auto transition-colors duration-150 ${
          isLight ? 'fletchwise-right-bg-light' : 'fletchwise-right-bg'
        }`}
      >
        <RightCanvasRings theme={theme} />

        {/* Search, shared by all tabs */}
        <div
          className={`relative z-20 flex items-center justify-between gap-4 border-b px-5 py-3 lg:px-7 ${
            isLight ? 'border-[#E2DDF8]/80' : 'border-white/[0.06]'
          }`}
        >
          <div className="relative w-full max-w-[430px]">
            <Search
              aria-hidden="true"
              className={`pointer-events-none absolute left-3.5 top-1/2 h-4 w-4 -translate-y-1/2 ${mutedText}`}
            />
            <input
              type="search"
              aria-label="Search jobs"
              value={filters.search}
              onChange={(e) => {
                changeFilters({ search: e.target.value });
                // Only home and jobs show search results, so open the jobs tab from the others.
                if (activeTab !== 'home') setActiveTab('jobs');
              }}
              placeholder="Search jobs, companies, skills..."
              className={`h-[38px] w-full rounded-[10px] border pl-10 pr-3.5 text-[13px] transition-colors focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${
                isLight
                  ? 'border-[#DFDAFA] bg-white/90 text-[#141122] placeholder:text-[#746E91]'
                  : 'border-white/[0.1] bg-[#1C1230]/80 text-white placeholder:text-[#9A91B4]'
              }`}
            />
          </div>
          {showsJobs && (
            <span
              className={`shrink-0 rounded-full border px-3 py-1 text-[11.5px] font-semibold ${
                isLight
                  ? 'border-[#FCD34D] bg-[#FEF3C7] text-[#92400E]'
                  : 'border-[#F59E0B]/35 bg-[#3D250E] text-[#FBBF24]'
              }`}
            >
              Sample jobs
            </span>
          )}
        </div>

        <div className="relative z-10 flex-1 px-5 py-4 lg:px-7">
          {activeTab === 'home' && (
            <div className="mx-auto flex w-full max-w-[1160px] flex-col gap-3.5">
              <section className="rounded-[16px] bg-gradient-to-r from-[#5833D1] via-[#9C3CC0] to-[#C2410C] px-5 py-4 text-white shadow-[0_14px_34px_-12px_rgba(124,58,237,0.55)]">
                <h1 className="text-[19px] font-extrabold leading-tight tracking-[-0.02em] sm:text-[22px]">
                  {getTimeGreeting()}, {firstName} – {DASHBOARD_JOBS.length} jobs matched
                </h1>
                <p className="mt-1 text-[12.5px] text-white/90 sm:text-[13.5px]">
                  Based on your {jobPreferences.primaryRole} profile and preferences
                </p>
              </section>

              <JobFilterBar theme={theme} filters={filters} onChange={changeFilters} />

              <div className="grid grid-cols-1 gap-3.5 xl:grid-cols-[1fr_256px]">
                {filteredJobs.length > 0
                  ? renderJobs(filteredJobs.slice(0, HOME_JOB_COUNT))
                  : noMatches}

                <div className="grid grid-cols-1 content-start gap-3.5 sm:grid-cols-2 xl:grid-cols-1">
                  <section
                    className={`flex flex-col items-center rounded-[14px] border p-4 text-center backdrop-blur-sm ${panel}`}
                  >
                    <h2 className="w-full text-left text-[13.5px] font-bold">Profile completeness</h2>
                    <div className="relative my-2.5 flex h-[106px] w-[106px] items-center justify-center">
                      <svg aria-hidden="true" className="h-full w-full -rotate-90" viewBox="0 0 96 96">
                        <defs>
                          <linearGradient id="completeness-ring" x1="0%" y1="0%" x2="100%" y2="100%">
                            <stop offset="0%" stopColor="#3B82F6" />
                            <stop offset="100%" stopColor="#8B5CF6" />
                          </linearGradient>
                        </defs>
                        <circle
                          cx="48"
                          cy="48"
                          r={RING_RADIUS}
                          fill="none"
                          stroke={isLight ? '#EAE6FA' : 'rgba(255,255,255,0.09)'}
                          strokeWidth="7.5"
                        />
                        <circle
                          cx="48"
                          cy="48"
                          r={RING_RADIUS}
                          fill="none"
                          stroke="url(#completeness-ring)"
                          strokeWidth="7.5"
                          strokeLinecap="round"
                          strokeDasharray={RING_LENGTH}
                          strokeDashoffset={RING_LENGTH * (1 - completeness / 100)}
                        />
                      </svg>
                      <span className="absolute text-[21px] font-extrabold tabular-nums">
                        {completeness}%
                      </span>
                    </div>
                    <p className={`text-[11.5px] leading-snug ${mutedText}`}>{completenessHint}</p>
                    {completeness < 100 && (
                      <button
                        type="button"
                        onClick={() => setActiveTab(isResumeMissing ? 'resume' : 'profile')}
                        className={`mt-2 cursor-pointer text-[12px] font-semibold hover:underline ${
                          isLight ? 'text-[#4F46E5]' : 'text-[#A594FF]'
                        }`}
                      >
                        {isResumeMissing ? 'Add resume' : 'Complete profile'}
                      </button>
                    )}
                  </section>

                  <section className={`rounded-[14px] border p-4 backdrop-blur-sm ${panel}`}>
                    <h2 className="text-[13.5px] font-bold">Your activity</h2>
                    <dl className="mt-3 space-y-2.5 text-[12px]">
                      {activity.map(({ label, value }) => (
                        <div key={label} className="flex items-center justify-between gap-2">
                          <dt className={mutedText}>{label}</dt>
                          <dd className="font-bold tabular-nums">{value}</dd>
                        </div>
                      ))}
                    </dl>
                  </section>
                </div>
              </div>
            </div>
          )}

          {activeTab === 'jobs' && (
            <div className="mx-auto flex w-full max-w-[1160px] flex-col gap-3.5">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div>
                  <h1 className="text-[20px] font-extrabold tracking-[-0.02em]">Matched jobs</h1>
                  <p aria-live="polite" className={`text-[12.5px] ${mutedText}`}>
                    Showing {filteredJobs.length} of {DASHBOARD_JOBS.length} jobs
                  </p>
                </div>
                {hasActiveFilters(filters) && (
                  <button
                    type="button"
                    onClick={() => setFilters(NO_FILTERS)}
                    className={`cursor-pointer text-[12.5px] font-semibold hover:underline ${
                      isLight ? 'text-[#4F46E5]' : 'text-[#A594FF]'
                    }`}
                  >
                    Clear filters
                  </button>
                )}
              </div>
              <JobFilterBar theme={theme} filters={filters} onChange={changeFilters} />
              {filteredJobs.length > 0 ? renderJobs(filteredJobs) : noMatches}
            </div>
          )}

          {activeTab === 'saved' && (
            <div className="mx-auto flex w-full max-w-[1160px] flex-col gap-4">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <h1 className="text-[20px] font-extrabold tracking-[-0.02em]">
                  Saved and applied jobs
                </h1>
                <div
                  role="group"
                  aria-label="Choose a list"
                  className={`inline-flex rounded-[10px] border p-1 ${panel}`}
                >
                  {(['saved', 'applied'] as const).map((view) => (
                    <button
                      key={view}
                      type="button"
                      aria-pressed={savedView === view}
                      onClick={() => setSavedView(view)}
                      className={`cursor-pointer rounded-[7px] px-3.5 py-1.5 text-[12.5px] font-semibold transition-colors ${
                        savedView === view ? 'bg-[#2563EB] text-white' : mutedText
                      }`}
                    >
                      {view === 'saved'
                        ? `Saved (${savedIds.length})`
                        : `Applied (${appliedIds.length})`}
                    </button>
                  ))}
                </div>
              </div>

              {trackedJobs.length > 0 ? (
                renderJobs(trackedJobs)
              ) : (
                <div
                  className={`flex flex-col items-center justify-center rounded-[16px] border p-12 text-center ${panel}`}
                >
                  <Bookmark aria-hidden="true" className="h-8 w-8 text-[#7C5CFF] opacity-80" />
                  <p className="mt-3 text-[15px] font-bold">
                    {savedView === 'saved' ? 'No saved jobs yet' : 'No applied jobs yet'}
                  </p>
                  <button
                    type="button"
                    onClick={() => setActiveTab('jobs')}
                    className="mt-4 h-9 cursor-pointer rounded-lg bg-[#2563EB] px-4 text-[12.5px] font-semibold text-white hover:bg-[#1D4ED8]"
                  >
                    Browse jobs
                  </button>
                </div>
              )}
            </div>
          )}

          {activeTab === 'resume' && (
            <DashboardResumeTab
              theme={theme}
              skillsCompanies={skillsCompanies}
              onResumeChange={onResumeChange}
            />
          )}

          {activeTab === 'alerts' && (
            <DashboardAlertsTab
              theme={theme}
              email={profile.email}
              enabled={alertsEnabled}
              onEnabledChange={onAlertsEnabledChange}
            />
          )}

          {activeTab === 'plan' && <DashboardPlanTab theme={theme} plan={plan} />}

          {activeTab === 'profile' && (
            <DashboardProfileTab
              theme={theme}
              account={account}
              onPasswordChange={(changed) => {
                onAccountChange(changed);
                onNotify('Your password is saved. Other devices are signed out.');
              }}
              profile={profile}
              jobPreferences={jobPreferences}
              skillsCompanies={skillsCompanies}
              plan={plan}
              alertsEnabled={alertsEnabled}
              onDetailsChange={onDetailsChange}
              onSelectTab={setActiveTab}
              onDeleteData={onDeleteData}
            />
          )}
        </div>
      </main>

      {openJob && (
        <JobDetailsModal
          job={openJob}
          isSaved={savedIds.includes(openJob.id)}
          isApplied={appliedIds.includes(openJob.id)}
          onToggleSaved={() => toggleSaved(openJob)}
          onToggleApplied={() => toggleApplied(openJob)}
          onClose={closeJob}
        />
      )}
    </div>
  );
}
