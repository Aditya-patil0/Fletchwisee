import React, {
  Fragment,
  lazy,
  Suspense,
  useEffect,
  useEffectEvent,
  useLayoutEffect,
  useRef,
  useState,
} from 'react';
import { Loader2 } from 'lucide-react';
import { motion, MotionConfig } from 'motion/react';
import { signOut, type CurrentUser } from './api/auth';
import { errorMessage } from './api/client';
import {
  addJobs,
  deleteAccount,
  getDashboard,
  getMoreJobs,
  markJob,
  NO_BILLING,
  saveDetails,
  requestAlertNow,
  setAlertsEnabled as saveAlertsEnabled,
  type Dashboard,
} from './api/dashboard';
import {
  ClockFeatureIcon,
  FletchwiseeLogoIcon,
  MailAlertFeatureIcon,
  SparkleIcon,
  TargetFeatureIcon,
} from './components/Icons';
import { LeftPanelRings, RightCanvasRings } from './components/BackgroundRings';
import { LegalPage } from './components/LegalPage';
import { AlertsStep, type AlertSlot, type AlertsPreferencesData } from './components/AlertsStep';
import { AllSetStep } from './components/AllSetStep';
import { CelebrationCanvas } from './components/CelebrationCanvas';
import { ChoosePlanStep, type PlanId } from './components/ChoosePlanStep';
import { DashboardView, type JobMarks } from './components/DashboardView';
import type { DetailsChanges } from './components/EditDetailsDialog';
import { JobPreferencesStep, type JobPreferencesData } from './components/JobPreferencesStep';
import { OnboardingSidebar } from './components/OnboardingSidebar';
import { PersonalDetailsCard, type UserProfileData } from './components/PersonalDetailsCard';
import {
  SkillsCompaniesStep,
  type ResumeFileData,
  type SkillsCompaniesData,
} from './components/SkillsCompaniesStep';
import { SignInCard } from './components/SignInCard';
import { UnsubscribeCard } from './components/UnsubscribeCard';
import { Toast } from './components/Toast';
import { FREE_PLAN_ALERTS } from './data/alertOptions';
import type { DashboardJob } from './data/dashboardJobs';
import {
  allowedPath,
  isAdminPath,
  isAppPath,
  LAST_STEP,
  navigate,
  stepFromPath,
  stepPath,
  UNSUBSCRIBE_PATH,
  LEGAL_PAGES,
  legalPageFromPath,
  legalPath,
  usePath,
} from './lib/navigation';
import { getMaxCompletedStep, type OnboardingRecord } from './lib/onboarding';
import { withPaymentLinks } from './lib/paymentLinks';
import { loadTheme, saveTheme, type Theme } from './lib/theme';

// Only admins open it, so it is loaded only when one does.
const AdminDashboardView = lazy(() => import('./components/AdminDashboardView'));

interface FeatureItem {
  id: string;
  title: string;
  description: string;
  icon: React.ReactNode;
}

const FEATURES: FeatureItem[] = [
  {
    id: 'fresh-jobs',
    title: 'Fresh jobs 3x a day',
    description: 'Newly opened roles delivered on time',
    icon: <ClockFeatureIcon />,
  },
  {
    id: 'matching',
    title: 'Only roles you care about',
    description: 'Hyper-filtered matching to your profile',
    icon: <TargetFeatureIcon />,
  },
  {
    id: 'alerts',
    title: 'Email alerts',
    description: 'Matching roles in your inbox at the times you pick',
    icon: <MailAlertFeatureIcon />,
  },
];

const EMPTY_PROFILE: UserProfileData = {
  fullName: '',
  email: '',
  countryIso: 'IN',
  phoneNumber: '',
  city: '',
  isWhatsApp: true,
  linkedinUrl: '',
  photoDataUrl: null,
};

// The two sets of starting answers below come from the design. The user can change them.
const DEFAULT_PREFERENCES: JobPreferencesData = {
  primaryRole: 'Full Stack Engineer',
  secondaryRole: 'Backend Engineer',
  workModes: ['Hybrid'],
  preferredLocations: [],
};

const DEFAULT_SKILLS_COMPANIES: SkillsCompaniesData = {
  skills: ['React', 'Node.js', 'TypeScript', 'PostgreSQL', 'Docker'],
  experience: '1–3 yrs',
  companyTypes: ['gcc', 'product'],
  dreamCompanies: ['Microsoft', 'Google', 'Atlassian', 'Uber'],
  qualification: 'B.Tech / B.E.',
  resume: null,
};

/** The parts of the dashboard that are not answers of the user. */
type DashboardLists = Pick<
  Dashboard,
  'roles' | 'jobs' | 'hasMoreJobs' | 'hasMoreOtherJobs' | 'recentAlerts' | 'billing' | 'onDemandPending'
>;

/** How long the user must be away before coming back loads the jobs again. */
const REFRESH_AFTER_MS = 2 * 60_000;

/** A paid plan chosen in onboarding, kept for this tab until the payment page opens, so a reload keeps it. */
const PLAN_CHOICE_KEY = 'fletchwisee.planChoice';
const readPaidChoice = (): PlanId | null => {
  const value = sessionStorage.getItem(PLAN_CHOICE_KEY);
  return value === 'pro' || value === 'premium' ? value : null;
};

const NO_LISTS: DashboardLists = {
  roles: [],
  jobs: [],
  hasMoreJobs: false,
  hasMoreOtherJobs: false,
  recentAlerts: [],
  billing: NO_BILLING,
  onDemandPending: false,
};

/** The footer's short names of the policy pages. */
const FOOTER_LABELS = {
  terms: 'Terms',
  privacy: 'Privacy',
  refunds: 'Refunds',
  contact: 'Contact',
} as const;

/** The starting answers of step 2, without roles that an admin removed. */
function getDefaultPreferences(roles: string[], city = ''): JobPreferencesData {
  const { primaryRole, secondaryRole } = DEFAULT_PREFERENCES;
  return {
    ...DEFAULT_PREFERENCES,
    primaryRole: roles.includes(primaryRole) ? primaryRole : '',
    secondaryRole: roles.includes(secondaryRole) ? secondaryRole : '',
    // Suggest the current city as the first preferred location.
    preferredLocations: city.trim() ? [city.trim()] : [],
  };
}

// Heading id of each step, used to label it for screen readers.
const STEP_HEADING_IDS = [
  'personal-details-heading',
  'job-preferences-heading',
  'skills-companies-heading',
  'choose-plan-heading',
  'alerts-heading',
  'all-set-heading',
];

export default function App() {
  const path = usePath();
  // True until we know whether the browser still has a session from an earlier visit.
  const [checkingSession, setCheckingSession] = useState(true);
  // The user as the API knows them. Null when signed out.
  const [account, setAccount] = useState<CurrentUser | null>(null);
  const [lists, setLists] = useState<DashboardLists>(NO_LISTS);
  const [theme, setTheme] = useState<Theme>(loadTheme);
  const [profile, setProfile] = useState<UserProfileData>(EMPTY_PROFILE);
  const [jobPreferences, setJobPreferences] = useState<JobPreferencesData>(DEFAULT_PREFERENCES);
  const [skillsCompanies, setSkillsCompanies] =
    useState<SkillsCompaniesData>(DEFAULT_SKILLS_COMPANIES);
  const [selectedPlan, setSelectedPlan] = useState<PlanId | null>(null);
  // The plan picked in onboarding. A paid one is only a wish until the payment page after the last step.
  const [planChoice, setPlanChoice] = useState<PlanId | null>(null);
  // The paid plan whose payment page the Plan tab opens once, right after onboarding.
  const [checkoutAfterOnboarding, setCheckoutAfterOnboarding] = useState<PlanId | null>(null);
  const [alertsEnabled, setAlertsEnabled] = useState(true);
  const [unsubscribed, setUnsubscribed] = useState(false);
  const [alertSlots, setAlertSlots] = useState<AlertSlot[]>(FREE_PLAN_ALERTS.slots);
  // Highest completed step; -1 means none. Controls which steps and pages open.
  const [maxCompletedStep, setMaxCompletedStep] = useState(-1);
  // True when the account had finished onboarding already when it was opened (sign-in or reload).
  // Such a user never sees an onboarding step again, whatever address the browser still holds.
  const [wasOnboarded, setWasOnboarded] = useState(false);
  const [isSaving, setIsSaving] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const dismissRef = useRef<number | null>(null);
  const savingRef = useRef(false);
  // Changes with every sign-in and sign-out, so a late answer cannot end up with the wrong user.
  const sessionRef = useRef(0);
  // Small changes are sent one after the other, so the last click wins.
  const queueRef = useRef<Promise<void>>(Promise.resolve());
  // The marks of changed jobs as the API has them, to go back to when a change fails.
  const storedMarksRef = useRef(new Map<string, JobMarks>());
  // When the jobs were loaded last, to load them again when the user comes back after a while.
  const loadedAtRef = useRef(0);
  const savedCountRef = useRef(0);

  // What to show comes from the address and from who is signed in. A signed-out user gets the
  // sign-in screen at any address, and goes on to that address afterwards.
  // The API checks the role again on every admin call; this only decides what to show.
  const isAdmin = account?.role === 'admin';
  const showAdmin = isAdmin && isAdminPath(path);
  const isSignedIn = profile.email !== '';
  // The unsubscribe link from an email opens for everyone, also while someone is signed in.
  const showUnsubscribe = path.split('?')[0] === UNSUBSCRIBE_PATH;
  // The policy pages also open for everyone, signed in or not.
  const legalPage = legalPageFromPath(path);
  const showAuth = !isSignedIn || showUnsubscribe || legalPage !== null;
  const pagePath =
    !showAuth && !showAdmin
      ? allowedPath(wasOnboarded && stepFromPath(path) !== -1 ? '/dashboard' : path, maxCompletedStep)
      : path;
  const onboardingStep = showAuth ? -1 : stepFromPath(pagePath); // -1: not in onboarding
  const showDashboard = !showAuth && !showAdmin && onboardingStep === -1;

  // Slides forward (1) or back (-1), also when the browser's buttons change the step.
  const [slide, setSlide] = useState({ step: onboardingStep, direction: 1 });
  if (slide.step !== onboardingStep) {
    setSlide({ step: onboardingStep, direction: onboardingStep > slide.step ? 1 : -1 });
  }

  // A layout effect, so the address and the page change together.
  useLayoutEffect(() => {
    navigate(pagePath, { replace: true });
  }, [pagePath]);

  useEffect(
    () => () => {
      if (dismissRef.current) window.clearTimeout(dismissRef.current);
    },
    []
  );

  // Sign-in and onboarding are always dark; the theme choice applies to the dashboards.
  // A layout effect, so a page never shows in the wrong theme first.
  useLayoutEffect(() => {
    const usesTheme = showAdmin || showDashboard;
    document.documentElement.classList.toggle('dark', !usesTheme || theme === 'dark');
  }, [showAdmin, showDashboard, theme]);

  const handleThemeChange = (next: Theme) => {
    setTheme(next);
    saveTheme(next);
  };

  const showNotification = (message: string) => {
    if (dismissRef.current) window.clearTimeout(dismissRef.current);
    setNotice(message);
    dismissRef.current = window.setTimeout(() => {
      setNotice(null);
    }, 4500);
  };

  /** Opens the app with the answers saved so far, so the user continues where they stopped. */
  const openUser = (
    user: Pick<CurrentUser, 'email' | 'fullName'>,
    saved: OnboardingRecord,
    newLists: DashboardLists
  ) => {
    sessionRef.current += 1;
    storedMarksRef.current.clear();
    loadedAtRef.current = Date.now();
    setLists(newLists);
    setProfile({
      ...EMPTY_PROFILE,
      fullName: user.fullName ?? '',
      ...saved.profile,
      // The email always comes from the sign-in, never from saved answers.
      email: user.email,
    });
    setJobPreferences(
      saved.preferences ?? getDefaultPreferences(newLists.roles, saved.profile?.city)
    );
    setSkillsCompanies(saved.skillsCompanies ?? DEFAULT_SKILLS_COMPANIES);
    setSelectedPlan(saved.selectedPlan ?? null);
    setPlanChoice(readPaidChoice() ?? saved.selectedPlan ?? null);
    setAlertsEnabled(saved.alertsEnabled ?? true);
    setUnsubscribed(saved.unsubscribed ?? false);
    setAlertSlots(saved.alerts?.slots ?? FREE_PLAN_ALERTS.slots);
    setMaxCompletedStep(getMaxCompletedStep(saved));
    setWasOnboarded(getMaxCompletedStep(saved) >= LAST_STEP);
  };

  /** Opens the app for a user from the API. */
  const openAccount = ({ user, saved, ...newLists }: Dashboard) => {
    setAccount(user);
    openUser(user, saved, newLists);
  };

  /** A plan was bought or cancelled: the new dashboard replaces the old one, without resetting the page. */
  const handleBillingChange = ({ user, saved, ...newLists }: Dashboard) => {
    setAccount(user);
    setLists(newLists);
    setSelectedPlan(saved.selectedPlan ?? null);
    setAlertSlots(saved.alerts?.slots ?? FREE_PLAN_ALERTS.slots);
  };

  const finishSessionCheck = useEffectEvent((dashboard: Dashboard | null) => {
    if (dashboard) openAccount(dashboard);
    setCheckingSession(false);
  });

  useEffect(() => {
    let ignore = false;
    void getDashboard().then((dashboard) => {
      if (!ignore) finishSessionCheck(dashboard);
    });
    return () => {
      ignore = true;
    };
  }, []);

  const goToStep = (next: number) => {
    if (next < 0 || next > LAST_STEP) return;
    navigate(stepPath(next));
  };

  /**
   * Saves one or more parts of the answers. Returns false if that failed: the user then sees why, and
   * their input stays as it is.
   */
  const save = async (changes: OnboardingRecord): Promise<boolean> => {
    if (savingRef.current) return false; // clicked twice
    const session = sessionRef.current;
    savingRef.current = true;
    setIsSaving(true);
    try {
      let stored = changes;
      if (account) {
        const { user, saved, ...newLists } = await saveDetails(changes);
        if (session !== sessionRef.current) return false;
        stored = saved;
        setAccount(user);
        savedCountRef.current += 1;
        setLists(newLists); // other preferences match other jobs
      } else {
        return false; // signed out: there is nowhere to save
      }
      // Only the saved parts: another step may hold input that is not saved yet.
      if (changes.profile && stored.profile) setProfile(stored.profile);
      if (changes.preferences && stored.preferences) setJobPreferences(stored.preferences);
      if (changes.skillsCompanies && stored.skillsCompanies) {
        const { resume } = changes.skillsCompanies; // the API does not store it yet
        setSkillsCompanies({ ...stored.skillsCompanies, resume });
      }
      if (changes.alerts && stored.alerts) setAlertSlots(stored.alerts.slots);
      setMaxCompletedStep((prev) => Math.max(prev, getMaxCompletedStep(stored)));
      return true;
    } catch (error) {
      if (session === sessionRef.current) showNotification(errorMessage(error));
      return false;
    } finally {
      savingRef.current = false;
      setIsSaving(false);
    }
  };

  const handlePersonalDetailsComplete = async (completed: UserProfileData) => {
    if (!(await save({ profile: completed }))) return;
    const isFirstTime = maxCompletedStep < 1;
    if (isFirstTime && jobPreferences.preferredLocations.length === 0) {
      setJobPreferences({ ...jobPreferences, preferredLocations: [completed.city.trim()] });
    }
    goToStep(1);
  };

  const handleJobPreferencesComplete = async (completed: JobPreferencesData) => {
    if (await save({ preferences: completed })) goToStep(2);
  };

  const handleSkillsCompaniesComplete = async (completed: SkillsCompaniesData) => {
    if (await save({ skillsCompanies: completed })) goToStep(3);
  };

  // A paid plan chosen in onboarding that can be bought now: the last step leads to its payment page.
  const paidChoice =
    planChoice && planChoice !== 'free' && withPaymentLinks(lists.billing.availablePlans).includes(planChoice)
      ? planChoice
      : null;

  // Not sent to the API: every account starts on Free, and a paid plan starts only when its payment goes through.
  const handlePlanSelect = (plan: PlanId) => {
    setPlanChoice(plan);
    if (plan === 'free') sessionStorage.removeItem(PLAN_CHOICE_KEY);
    else sessionStorage.setItem(PLAN_CHOICE_KEY, plan);
    setMaxCompletedStep((prev) => Math.max(prev, 3));
    goToStep(4);
  };

  // The last answers. The API completes the onboarding with them.
  const handleAlertsComplete = async (alerts: AlertsPreferencesData) => {
    if (await save({ alerts })) goToStep(LAST_STEP);
  };

  // Not sent to the API, which cannot store resumes yet. The feature is switched off until then.
  const handleResumeChange = (resume: ResumeFileData | null) => {
    const updated = { ...skillsCompanies, resume };
    setSkillsCompanies(updated);
  };

  /** Sends a change that the page shows already, and takes it back if it fails. */
  const sendInBackground = (call: () => Promise<void>, undo: () => void) => {
    const session = sessionRef.current;
    queueRef.current = queueRef.current.then(async () => {
      if (session !== sessionRef.current) return;
      try {
        await call();
      } catch (error) {
        if (session !== sessionRef.current) return;
        undo();
        showNotification(errorMessage(error));
      }
    });
  };

  const handleAlertsEnabledChange = (enabled: boolean) => {
    setAlertsEnabled(enabled);
    if (enabled) setUnsubscribed(false); // switching on also undoes an unsubscribe
    if (!account) return;
    sendInBackground(
      () => saveAlertsEnabled(enabled),
      () => {
        setAlertsEnabled(!enabled);
        setUnsubscribed(unsubscribed);
      }
    );
  };

  const handleAlertSlotsChange = async (slots: AlertSlot[]) => {
    if (await save({ alerts: { channels: ['email'], slots } }))
      showNotification('Your alert times are saved.');
  };

  const handleSendAlertNow = async () => {
    if (!account) {
      showNotification('Sign in with Google to get on-demand emails.');
      return;
    }
    try {
      const message = await requestAlertNow();
      setLists((prev) => ({ ...prev, onDemandPending: true }));
      showNotification(message);
    } catch (error) {
      showNotification(errorMessage(error));
    }
  };

  const handleJobMarksChange = (job: DashboardJob, marks: JobMarks) => {
    const showMarks = (shown: JobMarks) =>
      setLists((prev) => ({
        ...prev,
        jobs: prev.jobs.map((other) => (other.id === job.id ? { ...other, ...shown } : other)),
      }));
    showMarks(marks);
    if (!account) return; // signed out: nothing to save

    const stored = storedMarksRef.current;
    if (!stored.has(job.id)) {
      stored.set(job.id, { isSaved: job.isSaved, isApplied: job.isApplied });
    }
    sendInBackground(
      async () => {
        await markJob(job.id, { saved: marks.isSaved, applied: marks.isApplied });
        stored.set(job.id, marks);
      },
      () => showMarks(stored.get(job.id)!)
    );
  };

  /**
   * Loads the jobs and recent alerts again, with the same one call, so jobs fetched since show up without signing
   * in again. Saved answers and open forms are left alone. Returns the number of new jobs, null if it failed, or
   * undefined if the answer was dropped.
   */
  const refreshLists = async (): Promise<number | null | undefined> => {
    if (!account) return undefined;
    const session = sessionRef.current;
    await queueRef.current; // saved and applied marks still on their way go first
    const queue = queueRef.current;
    const dashboard = await getDashboard();
    // Signed out, or a mark was clicked while loading: that answer may be older than the page.
    if (session !== sessionRef.current || queue !== queueRef.current) return undefined;
    if (!dashboard) return null;
    const { user, saved, ...newLists } = dashboard;
    const known = new Set(lists.jobs.map((job) => job.id));
    storedMarksRef.current.clear();
    loadedAtRef.current = Date.now();
    setAccount(user);
    setLists((prev) => ({
      ...newLists,
      jobs: addJobs(
        newLists.jobs,
        prev.jobs.filter(
          (job) =>
            (job.isMatch && newLists.hasMoreJobs) || (job.isOther && newLists.hasMoreOtherJobs)
        )
      ),
    }));
    setAlertsEnabled(saved.alertsEnabled ?? true); // an unsubscribe from an email turns them off
    setUnsubscribed(saved.unsubscribed ?? false);
    setAlertSlots(saved.alerts?.slots ?? FREE_PLAN_ALERTS.slots); // a smaller plan switches times off
    setSelectedPlan(saved.selectedPlan ?? null); // a plan paid for meanwhile shows at once
    return newLists.jobs.filter((job) => !known.has(job.id)).length;
  };

  const handleLoadMore = async (matches: boolean) => {
    const session = sessionRef.current;
    const savedCount = savedCountRef.current;
    try {
      const loaded = lists.jobs.filter((job) => (matches ? job.isMatch : job.isOther)).length;
      const { jobs, hasMore } = await getMoreJobs(matches, loaded);
      if (session !== sessionRef.current || savedCount !== savedCountRef.current) return;
      setLists((prev) => ({
        ...prev,
        jobs: addJobs(prev.jobs, jobs),
        [matches ? 'hasMoreJobs' : 'hasMoreOtherJobs']: hasMore,
      }));
    } catch (error) {
      showNotification(errorMessage(error));
    }
  };

  const handleRefresh = async () => {
    const added = await refreshLists();
    if (added === undefined) return;
    showNotification(
      added === null
        ? 'Could not load new jobs. Check your connection and try again.'
        : added === 0
          ? 'No new jobs since you opened the page.'
          : `${added} new ${added === 1 ? 'job' : 'jobs'}.`
    );
  };

  // Coming back to the tab after a while loads the jobs again. Jobs are fetched three times a day, so there is
  // no need to ask the API all the time.
  const refreshWhenBack = useEffectEvent(() => {
    if (showDashboard && account && Date.now() - loadedAtRef.current > REFRESH_AFTER_MS)
      void refreshLists();
  });
  useEffect(() => {
    const onVisible = () => document.visibilityState === 'visible' && refreshWhenBack();
    document.addEventListener('visibilitychange', onVisible);
    return () => document.removeEventListener('visibilitychange', onVisible);
  }, []);

  /** Forgets the user and returns to the sign-in screen. */
  const closeUser = () => {
    sessionRef.current += 1;
    setAccount(null);
    setWasOnboarded(false);
    setLists(NO_LISTS);
    setProfile(EMPTY_PROFILE);
    setJobPreferences(DEFAULT_PREFERENCES);
    setSkillsCompanies(DEFAULT_SKILLS_COMPANIES);
    setSelectedPlan(null);
    setAlertsEnabled(true);
    navigate('/', { replace: true });
  };

  const handleSignOut = async () => {
    // Leaving the screen while the session is still open would only look like signing out.
    if (account && !(await signOut())) {
      showNotification('Could not sign you out. Check your connection and try again.');
      return;
    }
    closeUser();
  };

  // Saves one edited form from the dashboard's profile tab.
  const handleDetailsChange = async (changes: DetailsChanges): Promise<boolean> => {
    const isSaved = await save(changes);
    if (isSaved) showNotification('Your changes are saved.');
    return isSaved;
  };

  const handleDeleteAccount = async () => {
    try {
      if (account) await deleteAccount();
    } catch (error) {
      showNotification(errorMessage(error));
      return;
    }
    closeUser();
    showNotification(account ? 'Your account is deleted.' : 'The sample answers are deleted.');
  };

  const isCelebrating = onboardingStep === LAST_STEP;
  const firstName = profile.fullName.trim().split(/\s+/)[0] || '';

  if (showAdmin) {
    return (
      <MotionConfig reducedMotion="user">
        <Suspense fallback={null}>
          <AdminDashboardView
            theme={theme}
            currentUserId={account?.id}
            onToggleTheme={handleThemeChange}
            onExit={() => navigate('/')}
            onNotify={showNotification}
          />
        </Suspense>
        <Toast message={notice} onDismiss={() => setNotice(null)} />
      </MotionConfig>
    );
  }

  if (showDashboard) {
    return (
      <MotionConfig reducedMotion="user">
        <DashboardView
          theme={theme}
          onToggleTheme={handleThemeChange}
          account={account}
          roles={lists.roles}
          jobs={lists.jobs}
          hasMoreJobs={lists.hasMoreJobs}
          hasMoreOtherJobs={lists.hasMoreOtherJobs}
          onLoadMore={handleLoadMore}
          recentAlerts={lists.recentAlerts}
          onDemandPending={lists.onDemandPending}
          billing={lists.billing}
          onBillingChange={handleBillingChange}
          checkoutPlan={checkoutAfterOnboarding}
          onCheckoutOpened={() => setCheckoutAfterOnboarding(null)}
          profile={profile}
          jobPreferences={jobPreferences}
          skillsCompanies={skillsCompanies}
          plan={selectedPlan ?? 'free'}
          alertsEnabled={alertsEnabled}
          unsubscribed={unsubscribed}
          onJobMarksChange={handleJobMarksChange}
          onResumeChange={handleResumeChange}
          onAlertsEnabledChange={handleAlertsEnabledChange}
          alertSlots={alertSlots}
          isSaving={isSaving}
          onAlertSlotsChange={handleAlertSlotsChange}
          onSendAlertNow={handleSendAlertNow}
          onDetailsChange={handleDetailsChange}
          onDeleteAccount={handleDeleteAccount}
          onLogout={handleSignOut}
          onNotify={showNotification}
          onRefresh={account ? handleRefresh : undefined}
        />
        <Toast message={notice} onDismiss={() => setNotice(null)} />
      </MotionConfig>
    );
  }

  // A page of the app was reloaded: do not show the sign-in screen's text before we know who it is.
  if (checkingSession && isAppPath(path)) {
    return (
      <div className="flex min-h-screen w-full items-center justify-center bg-[#140B21]">
        <Loader2 role="status" aria-label="Loading" className="h-7 w-7 animate-spin text-[#8B6BFF]" />
      </div>
    );
  }

  return (
    <MotionConfig reducedMotion="user">
      <div className="min-h-screen w-full flex flex-col lg:flex-row bg-[#140B21] text-white overflow-x-hidden">
        {/* Persistent Left Sidebar Panel */}
        <aside className="relative flex w-full shrink-0 flex-col justify-between overflow-hidden fletchwisee-left-bg border-b border-white/[0.08] px-5 py-4 sm:px-8 sm:py-6 lg:min-h-screen lg:w-[27.4%] lg:min-w-[332px] lg:max-w-[420px] lg:border-r lg:border-b-0 lg:px-8 lg:py-7">
          <LeftPanelRings />

          {/* Persistent Brand Header */}
          <header className="relative z-10 flex items-center gap-2.5">
            <a
              href="#top"
              onClick={(e) => e.preventDefault()}
              className="group inline-flex items-center gap-2.5 rounded-lg focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF]"
            >
              <span className="inline-flex items-center justify-center drop-shadow-[0_0_12px_rgba(124,92,255,0.6)] transition-transform duration-150 group-hover:scale-105">
                <FletchwiseeLogoIcon className="h-[28px] w-[28px] sm:h-[30px] sm:w-[30px]" />
              </span>
              <span className="text-[19px] sm:text-[21px] font-bold tracking-[-0.02em] text-white whitespace-nowrap">
                Fletchwisee
              </span>
            </a>
          </header>

          <div className="relative z-10 flex flex-1 flex-col">
            {showAuth ? (
              <motion.div
                key="sidebar-auth"
                initial={{ opacity: 0 }}
                animate={{ opacity: 1 }}
                transition={{ duration: 0.16 }}
                className="flex flex-1 flex-col justify-between"
              >
                <div className="my-auto py-8 lg:py-8">
                  <h1 className="text-[30px] sm:text-[36px] xl:text-[38px] font-extrabold leading-[1.12] tracking-[-0.03em] text-white">
                    <span className="block">Your next role,</span>
                    <span className="block text-[#8466FF]">delivered.</span>
                  </h1>

                  <div className="mt-4 sm:mt-5">
                    <span className="inline-flex items-center gap-1.5 rounded-[7px] border border-[#7D431E]/65 bg-[#2A1811]/90 px-2.5 py-[5px] text-[12px] font-semibold tracking-[0.005em] text-[#F18339] select-none">
                      <span className="opacity-85">[</span>
                      <SparkleIcon className="h-[11px] w-[11px] text-[#F5853B]" />
                      <span>Fresh today</span>
                      <span className="opacity-85">]</span>
                    </span>
                  </div>

                  <ul className="mt-7 sm:mt-9 space-y-5 sm:space-y-6">
                    {FEATURES.map((feature) => (
                      <li
                        key={feature.id}
                        className="group -mx-2 flex items-start gap-3.5 rounded-xl px-2 py-1 transition-colors duration-150 hover:bg-white/[0.03]"
                      >
                        <div className="mt-0.5 shrink-0 transition-transform duration-150 group-hover:scale-105">
                          {feature.icon}
                        </div>
                        <div className="min-w-0">
                          <p className="text-[14.5px] font-semibold leading-[1.35] text-[#F5F3FA]">
                            {feature.title}
                          </p>
                          <p className="mt-0.5 text-[12.5px] font-normal leading-[1.4] text-[#837A97]">
                            {feature.description}
                          </p>
                        </div>
                      </li>
                    ))}
                  </ul>
                </div>

                <footer className="border-t border-white/[0.08] pt-4 text-[12px] text-[#6B6380]">
                  <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
                    <span>© 2026 Fletchwisee</span>
                    <span aria-hidden="true" className="opacity-60">
                      ·
                    </span>
                    {LEGAL_PAGES.map((page, index) => (
                      <Fragment key={page}>
                        {index > 0 && (
                          <span aria-hidden="true" className="opacity-60">
                            ·
                          </span>
                        )}
                        <a
                          href={legalPath(page)}
                          onClick={(event) => {
                            event.preventDefault();
                            navigate(legalPath(page));
                          }}
                          className="transition-colors duration-150 hover:text-[#B9B0CE] focus-visible:outline-none focus-visible:text-white focus-visible:underline"
                        >
                          {FOOTER_LABELS[page]}
                        </a>
                      </Fragment>
                    ))}
                  </div>
                </footer>
              </motion.div>
            ) : (
              <motion.div
                key="sidebar-onboarding"
                initial={{ opacity: 0 }}
                animate={{ opacity: 1 }}
                transition={{ duration: 0.16 }}
                className="flex flex-1 flex-col"
              >
                <OnboardingSidebar
                  activeStepIndex={onboardingStep}
                  maxCompletedIndex={maxCompletedStep}
                  maxImplementedIndex={LAST_STEP}
                  firstName={firstName}
                  onSelectStep={goToStep}
                  onSignOut={handleSignOut}
                />
              </motion.div>
            )}
          </div>
        </aside>

        {/* Right Animated Canvas */}
        <main className="relative flex flex-1 flex-col items-center justify-center overflow-hidden fletchwisee-right-bg px-4 py-8 sm:px-8 sm:py-10 lg:px-12">
          <RightCanvasRings />
          <CelebrationCanvas active={isCelebrating} />

          <div className="relative z-30 flex w-full justify-center">
            {showAuth ? (
              <motion.div
                key="stage-auth"
                initial={{ opacity: 0, y: 6 }}
                animate={{ opacity: 1, y: 0 }}
                transition={{ duration: 0.16, ease: [0.22, 1, 0.36, 1] }}
                className="flex w-full justify-center"
              >
                {checkingSession ? (
                  <Loader2
                    role="status"
                    aria-label="Loading"
                    className="h-7 w-7 animate-spin text-[#8B6BFF]"
                  />
                ) : legalPage ? (
                  <LegalPage page={legalPage} onClose={() => navigate('/')} />
                ) : showUnsubscribe ? (
                  <UnsubscribeCard onDone={() => navigate('/', { replace: true })} />
                ) : (
                  <SignInCard onSignedIn={openAccount} />
                )}
              </motion.div>
            ) : (
              <motion.section
                key={`onboarding-step-${onboardingStep}`}
                aria-labelledby={STEP_HEADING_IDS[onboardingStep]}
                aria-busy={isSaving}
                initial={{ opacity: 0, x: 12 * slide.direction }}
                animate={{ opacity: 1, x: 0 }}
                transition={{ duration: 0.14, ease: [0.22, 1, 0.36, 1] }}
                // The plan step has its own cards, so it goes straight on the background.
                className={
                  onboardingStep === 3
                    ? 'flex w-full justify-center'
                    : 'dim-while-busy w-full max-w-[640px] rounded-[18px] bg-white px-5 py-6 shadow-[0_24px_60px_-14px_rgba(6,2,18,0.65)] sm:px-9 sm:py-8'
                }
              >
                {onboardingStep === 0 && (
                  <PersonalDetailsCard
                    profile={profile}
                    onChange={setProfile}
                    onComplete={handlePersonalDetailsComplete}
                  />
                )}
                {onboardingStep === 1 && (
                  <JobPreferencesStep
                    roles={lists.roles}
                    data={jobPreferences}
                    onChange={setJobPreferences}
                    onBack={() => goToStep(0)}
                    onNext={handleJobPreferencesComplete}
                  />
                )}
                {onboardingStep === 2 && (
                  <SkillsCompaniesStep
                    data={skillsCompanies}
                    onChange={setSkillsCompanies}
                    onBack={() => goToStep(1)}
                    onNext={handleSkillsCompaniesComplete}
                  />
                )}
                {onboardingStep === 3 && (
                  <ChoosePlanStep
                    firstName={firstName}
                    selectedPlan={planChoice}
                    availablePlans={withPaymentLinks(lists.billing.availablePlans)}
                    onSelectPlan={handlePlanSelect}
                    onBack={() => goToStep(2)}
                  />
                )}
                {onboardingStep === 4 && (
                  <AlertsStep
                    userEmail={profile.email}
                    onBack={() => goToStep(3)}
                    onFinish={handleAlertsComplete}
                  />
                )}
                {onboardingStep === 5 && (
                  <AllSetStep
                    firstName={firstName}
                    primaryRole={jobPreferences.primaryRole}
                    workModes={jobPreferences.workModes}
                    preferredLocations={jobPreferences.preferredLocations}
                    currentCity={profile.city}
                    plan={selectedPlan ?? 'free'}
                    alertSlots={['morning']}
                    celebrating={isCelebrating}
                    paidChoice={paidChoice}
                    onOpenDashboard={() => {
                      sessionStorage.removeItem(PLAN_CHOICE_KEY);
                      if (paidChoice) {
                        setCheckoutAfterOnboarding(paidChoice);
                        navigate('/dashboard/plan');
                      } else {
                        navigate('/dashboard');
                      }
                    }}
                  />
                )}
              </motion.section>
            )}
          </div>

          <Toast message={notice} onDismiss={() => setNotice(null)} />
        </main>
      </div>
    </MotionConfig>
  );
}
