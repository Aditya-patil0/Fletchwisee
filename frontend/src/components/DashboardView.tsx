import { useCallback, useEffect, useMemo, useState } from 'react';
import { Bookmark, RotateCw, Search } from 'lucide-react';
import type { CurrentUser } from '../api/auth';
import type { Billing, Dashboard, RecentAlert } from '../api/dashboard';
import type { DashboardJob } from '../data/dashboardJobs';
import { isResumeEnabled } from '../lib/features';
import { getDailyQuote, partOfDay, type PartOfDay } from '../lib/dailyThought';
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
import { HomeFilterCard } from './HomeFilterCard';
import type { DetailsChanges } from './EditDetailsDialog';
import { JobCard } from './JobCard';
import { JobDetailsModal } from './JobDetailsModal';
import { JobFilterBar } from './JobFilterBar';
import type { JobPreferencesData } from './JobPreferencesStep';
import type { UserProfileData } from './PersonalDetailsCard';
import type { ResumeFileData, SkillsCompaniesData } from './SkillsCompaniesStep';
import type { AlertSlot } from './AlertsStep';
import { usePlans } from '../data/plans';

/** What the user noted about a job. */
export type JobMarks = Pick<DashboardJob, 'isSaved' | 'isApplied'>;

interface DashboardViewProps {
  theme: Theme;
  onToggleTheme: (next: Theme) => void;
  /** The user as the API knows them, or null before it has loaded. */
  account: CurrentUser | null;
  /** Names of the roles the user can choose from. */
  roles: string[];
  /** Matching, saved, applied and other open jobs. */
  jobs: DashboardJob[];
  /** True if more jobs match than `jobs` holds. */
  hasMoreJobs: boolean;
  hasMoreOtherJobs?: boolean;
  onLoadMore?: (matches: boolean) => Promise<void>;
  recentAlerts: RecentAlert[];
  /** True while an on-demand email was asked for and is not sent yet. */
  onDemandPending?: boolean;
  billing: Billing;
  /** Called with the new dashboard after a plan was bought or cancelled. */
  onBillingChange: (dashboard: Dashboard) => void;
  /** A paid plan whose payment page the Plan tab opens once, right after onboarding. */
  checkoutPlan?: PlanId | null;
  onCheckoutOpened?: () => void;
  profile: UserProfileData;
  jobPreferences: JobPreferencesData;
  skillsCompanies: SkillsCompaniesData;
  plan: PlanId;
  alertsEnabled: boolean;
  /** True if the alerts are off because the user unsubscribed from an email. */
  unsubscribed?: boolean;
  /** The alert times that are switched on. */
  alertSlots: AlertSlot[];
  /** True while answers are being saved. */
  isSaving: boolean;
  onAlertSlotsChange: (slots: AlertSlot[]) => void;
  /** Asks for an email with the new jobs now (Premium). */
  onSendAlertNow: () => Promise<void>;
  onJobMarksChange: (job: DashboardJob, marks: JobMarks) => void;
  onResumeChange: (resume: ResumeFileData | null) => void;
  onAlertsEnabledChange: (enabled: boolean) => void;
  onDetailsChange: (changes: DetailsChanges) => Promise<boolean>;
  onDeleteAccount: () => Promise<void>;
  onLogout: () => void;
  onNotify: (message: string) => void;
  /** Loads the jobs again. */
  onRefresh?: () => Promise<void>;
}

const HOME_MATCH_COUNT = 4;
const HOME_OTHER_COUNT = 3;

// Tabs that list jobs, and so show the "Sample jobs" label.
const JOB_TABS: DashboardTab[] = ['home', 'jobs', 'saved'];

const RING_RADIUS = 38;
const RING_LENGTH = 2 * Math.PI * RING_RADIUS;

const GREETINGS: Record<PartOfDay, string> = {
  morning: 'Good morning',
  afternoon: 'Good afternoon',
  evening: 'Good evening',
};

/** The part of the day, checked every minute, so the greeting and the quote change while the page stays open. */
function usePartOfDay(): PartOfDay {
  const [part, setPart] = useState(partOfDay);
  useEffect(() => {
    const timer = setInterval(() => setPart(partOfDay()), 60_000);
    return () => clearInterval(timer);
  }, []);
  return part;
}

/**
 * User dashboard: home, all jobs, saved or applied jobs, resume, alerts, plan and profile.
 * The parent owns the data, which comes from the API.
 */
export function DashboardView({
  theme,
  onToggleTheme,
  account,
  roles,
  jobs,
  hasMoreJobs,
  hasMoreOtherJobs = false,
  onLoadMore,
  recentAlerts,
  onDemandPending = false,
  billing,
  onBillingChange,
  checkoutPlan = null,
  onCheckoutOpened,
  profile,
  jobPreferences,
  skillsCompanies,
  plan,
  alertsEnabled,
  unsubscribed,
  alertSlots,
  isSaving,
  onAlertSlotsChange,
  onSendAlertNow,
  onJobMarksChange,
  onResumeChange,
  onAlertsEnabledChange,
  onDetailsChange,
  onDeleteAccount,
  onLogout,
  onNotify,
  onRefresh,
}: DashboardViewProps) {
  const plans = usePlans();
  const isLight = theme === 'light';
  const activeTab = dashboardTabFromPath(usePath());
  const setActiveTab = (tab: DashboardTab) => navigate(dashboardPath(tab));
  const part = usePartOfDay();
  const quote = getDailyQuote();
  const [filters, setFilters] = useState<JobFilters>(NO_FILTERS);
  const [savedView, setSavedView] = useState<'saved' | 'applied'>('saved');
  const [openJobId, setOpenJobId] = useState<string | null>(null);
  const [isRefreshing, setIsRefreshing] = useState(false);
  const [isLoadingMore, setIsLoadingMore] = useState(false);
  const openJob = jobs.find((job) => job.id === openJobId);

  const matchedJobs = useMemo(() => jobs.filter((job) => job.isMatch), [jobs]);
  const otherJobs = useMemo(() => jobs.filter((job) => job.isOther), [jobs]);
  const openJobs = useMemo(() => [...matchedJobs, ...otherJobs], [matchedJobs, otherJobs]);
  const filteredJobs = useMemo(() => filterJobs(matchedJobs, filters), [matchedJobs, filters]);
  const filteredOthers = useMemo(() => filterJobs(otherJobs, filters), [otherJobs, filters]);
  const homeMatches = filteredJobs.slice(0, HOME_MATCH_COUNT);
  const homeOthers = filteredOthers.slice(0, HOME_OTHER_COUNT);
  const savedJobs = jobs.filter((job) => job.isSaved);
  const appliedJobs = jobs.filter((job) => job.isApplied);
  const trackedJobs = savedView === 'saved' ? savedJobs : appliedJobs;
  // The API sends the newest matches only.
  const matchCount = `${matchedJobs.length}${hasMoreJobs ? '+' : ''}`;
  const hasNoJobs = matchedJobs.length === 0;

  const firstName = profile.fullName.trim().split(/\s+/)[0] || 'there';
  const completeness = getProfileCompleteness(profile, jobPreferences, skillsCompanies);

  const { panel, mutedText } = getDashboardStyles(theme);
  const showsJobs = JOB_TABS.includes(activeTab);

  const changeFilters = (changes: Partial<JobFilters>) =>
    setFilters((prev) => ({ ...prev, ...changes }));
  const closeJob = useCallback(() => setOpenJobId(null), []);

  const toggleSaved = (job: DashboardJob) =>
    onJobMarksChange(job, { isSaved: !job.isSaved, isApplied: job.isApplied });
  const toggleApplied = (job: DashboardJob) => {
    onJobMarksChange(job, { isSaved: job.isSaved, isApplied: !job.isApplied });
    onNotify(
      job.isApplied
        ? `${job.title} is no longer marked as applied.`
        : `${job.title} marked as applied.`
    );
  };

  const renderJobs = (shown: DashboardJob[], columns = 'sm:grid-cols-2 lg:grid-cols-3') => (
    <div className={`grid grid-cols-1 content-start gap-3.5 ${columns}`}>
      {shown.map((job) => (
        <JobCard
          key={job.id}
          job={job}
          theme={theme}
          onOpen={() => setOpenJobId(job.id)}
          onToggleSaved={() => toggleSaved(job)}
          onToggleApplied={() => toggleApplied(job)}
        />
      ))}
    </div>
  );

  const filterBar = openJobs.length > 0 && (
    <JobFilterBar theme={theme} jobs={openJobs} filters={filters} onChange={changeFilters} />
  );

  const linkClass = `cursor-pointer text-[12.5px] font-semibold hover:underline ${
    isLight ? 'text-[#4F46E5]' : 'text-[#A594FF]'
  }`;

  const loadMoreButton = (matches: boolean) => (
    <button
      type="button"
      disabled={isLoadingMore}
      onClick={async () => {
        setIsLoadingMore(true);
        await onLoadMore?.(matches);
        setIsLoadingMore(false);
      }}
      className={`h-9 cursor-pointer self-center rounded-lg border px-4 text-[12.5px] font-semibold disabled:cursor-default disabled:opacity-60 ${panel}`}
    >
      {isLoadingMore ? 'Loading…' : matches ? 'Show more matching jobs' : 'Show more jobs'}
    </button>
  );

  const noMatches = (
    <div
      className={`flex flex-col items-center justify-center rounded-[14px] border p-10 text-center ${panel}`}
    >
      <p className="text-[15px] font-bold">
        {hasNoJobs ? 'No matching jobs yet' : 'No jobs match these filters'}
      </p>
      {hasNoJobs && (
        <p className={`mt-1.5 max-w-[360px] text-[12.5px] leading-relaxed ${mutedText}`}>
          New jobs show here when they match your roles, company types, work mode and locations.
        </p>
      )}
      <button
        type="button"
        onClick={() => (hasNoJobs ? setActiveTab('profile') : setFilters(NO_FILTERS))}
        className="mt-3.5 h-9 cursor-pointer rounded-lg bg-[#2563EB] px-4 text-[12.5px] font-semibold text-white hover:bg-[#1D4ED8]"
      >
        {hasNoJobs ? 'Review preferences' : 'Reset filters'}
      </button>
    </div>
  );

  const sectionHeading = (id: string, title: string, link: string, show: boolean) => (
    <div className="flex items-end justify-between gap-3">
      <h2 id={id} className="text-[16px] font-extrabold tracking-[-0.02em]">
        {title}
      </h2>
      {show && (
        <button type="button" onClick={() => setActiveTab('jobs')} className={linkClass}>
          {link}
        </button>
      )}
    </div>
  );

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
        savedCount={savedJobs.length}
        onLogout={onLogout}
        onOpenAdmin={account?.role === 'admin' ? () => navigate('/admin') : undefined}
      />

      <main
        className={`relative flex flex-1 flex-col overflow-y-auto transition-colors duration-150 ${
          isLight ? 'fletchwisee-right-bg-light' : 'fletchwisee-right-bg'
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
              id="dashboard-search"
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
          {showsJobs && onRefresh && (
            <button
              type="button"
              aria-label="Load new jobs"
              title="Load new jobs"
              disabled={isRefreshing}
              onClick={async () => {
                setIsRefreshing(true);
                await onRefresh();
                setIsRefreshing(false);
              }}
              className={`flex h-[38px] w-[38px] shrink-0 cursor-pointer items-center justify-center rounded-[10px] border transition-colors disabled:cursor-default ${
                isLight
                  ? 'border-[#DFDAFA] bg-white/90 text-[#4F46E5] hover:bg-[#F5F2FE]'
                  : 'border-white/[0.1] bg-[#1C1230]/80 text-[#C4B5FD] hover:bg-[#2A1D45]'
              }`}
            >
              <RotateCw
                aria-hidden="true"
                className={`h-4 w-4 ${isRefreshing ? 'animate-spin' : ''}`}
              />
            </button>
          )}
        </div>

        <div className="relative z-10 flex-1 px-4 pt-4 pb-24 sm:px-5 lg:px-7 lg:pb-4">
          {activeTab === 'home' && (
            <div className="mx-auto flex w-full max-w-[1160px] flex-col gap-3.5">
              <section className="rounded-[16px] bg-gradient-to-r from-[#5833D1] via-[#9C3CC0] to-[#C2410C] px-5 py-4 text-white shadow-[0_14px_34px_-12px_rgba(124,58,237,0.55)]">
                <h1 className="text-[19px] font-extrabold leading-tight tracking-[-0.02em] sm:text-[22px]">
                  {GREETINGS[part]}, {firstName}
                </h1>
                <figure className="mt-2 flex gap-2.5">
                  <span aria-hidden="true" className="font-quote -mt-1.5 text-[40px] leading-none text-white/45">
                    “
                  </span>
                  <div className="min-w-0">
                    <blockquote className="font-quote text-[17px] leading-snug font-medium text-white italic sm:text-[19px]">
                      {quote.text}
                    </blockquote>
                    <figcaption className="mt-1 text-[12px] font-semibold tracking-wide text-white/75">
                      — {quote.author}
                    </figcaption>
                  </div>
                </figure>
              </section>

              <div className="grid grid-cols-1 gap-3.5 xl:grid-cols-[1fr_272px]">
                <div className="flex min-w-0 flex-col gap-5">
                  <section aria-labelledby="top-matches-heading" className="flex flex-col gap-3">
                    {sectionHeading('top-matches-heading', 'Top matches', 'See all matches', filteredJobs.length > 0)}
                    {homeMatches.length > 0 ? renderJobs(homeMatches, 'md:grid-cols-2') : noMatches}
                  </section>
                  {homeOthers.length > 0 && (
                    <section aria-labelledby="home-other-heading" className="flex flex-col gap-3">
                      {sectionHeading('home-other-heading', 'Beyond your search', 'See more in Jobs', true)}
                      {renderJobs(homeOthers, 'sm:grid-cols-2 lg:grid-cols-3')}
                    </section>
                  )}
                </div>

                <div className="grid grid-cols-1 content-start gap-3.5 sm:grid-cols-2 xl:grid-cols-1">
                  <section
                    className={`flex flex-col items-center rounded-[16px] border p-4 text-center backdrop-blur-sm ${panel}`}
                  >
                    <h2 className="w-full text-left text-[13.5px] font-bold">
                      Profile completeness
                    </h2>
                    <div className="relative my-2.5 flex h-[106px] w-[106px] items-center justify-center">
                      <svg
                        aria-hidden="true"
                        className="h-full w-full -rotate-90"
                        viewBox="0 0 96 96"
                      >
                        <defs>
                          <linearGradient
                            id="completeness-ring"
                            x1="0%"
                            y1="0%"
                            x2="100%"
                            y2="100%"
                          >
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

                  {openJobs.length > 0 && (
                    <HomeFilterCard theme={theme} jobs={openJobs} filters={filters} onChange={changeFilters} />
                  )}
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
                    Showing {filteredJobs.length} of {matchCount} jobs
                  </p>
                </div>
                {hasActiveFilters(filters) && (
                  <button
                    type="button"
                    onClick={() => setFilters(NO_FILTERS)}
                    className={linkClass}
                  >
                    Clear filters
                  </button>
                )}
              </div>
              {filterBar}
              {filteredJobs.length > 0 ? renderJobs(filteredJobs) : noMatches}
              {hasMoreJobs && onLoadMore && loadMoreButton(true)}

              {otherJobs.length > 0 && (
                <section aria-labelledby="other-jobs-heading" className="mt-3 flex flex-col gap-3.5">
                  <div>
                    <h2 id="other-jobs-heading" className="text-[17px] font-extrabold tracking-[-0.02em]">
                      Beyond your search
                    </h2>
                    <p className={`text-[12.5px] ${mutedText}`}>
                      Showing {filteredOthers.length} of {otherJobs.length}
                      {hasMoreOtherJobs ? '+' : ''} other open jobs, your roles first. They do not fit
                      all your preferences and are not emailed.
                    </p>
                  </div>
                  {filteredOthers.length > 0 && renderJobs(filteredOthers)}
                  {hasMoreOtherJobs && onLoadMore && loadMoreButton(false)}
                </section>
              )}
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
                        ? `Saved (${savedJobs.length})`
                        : `Applied (${appliedJobs.length})`}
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
              unsubscribed={unsubscribed}
              recentAlerts={recentAlerts}
              onDemandPending={onDemandPending}
              onEnabledChange={onAlertsEnabledChange}
              slots={alertSlots}
              maxSlots={plans[plan].limits.alertsPerDay}
              isSaving={isSaving}
              onSlotsChange={onAlertSlotsChange}
              onDemand={plans[plan].limits.onDemand}
              onSendNow={onSendAlertNow}
            />
          )}

          {activeTab === 'plan' && (
            <DashboardPlanTab
              theme={theme}
              plan={plan}
              email={profile.email}
              fullName={profile.fullName}
              billing={billing}
              onBillingChange={onBillingChange}
              checkoutPlan={checkoutPlan}
              onCheckoutOpened={onCheckoutOpened}
            />
          )}

          {activeTab === 'profile' && (
            <DashboardProfileTab
              theme={theme}
              profile={profile}
              roles={roles}
              jobPreferences={jobPreferences}
              skillsCompanies={skillsCompanies}
              plan={plan}
              alertsEnabled={alertsEnabled}
              onDetailsChange={onDetailsChange}
              onSelectTab={setActiveTab}
              onDeleteAccount={onDeleteAccount}
            />
          )}
        </div>
      </main>

      {openJob && (
        <JobDetailsModal
          job={openJob}
          onToggleSaved={() => toggleSaved(openJob)}
          onToggleApplied={() => toggleApplied(openJob)}
          onClose={closeJob}
        />
      )}
    </div>
  );
}
