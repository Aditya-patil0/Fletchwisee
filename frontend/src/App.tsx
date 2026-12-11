import React, {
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
import { getCurrentUser, signOut, type CurrentUser } from './api/auth';
import {
  ClockFeatureIcon,
  FletchwiseLogoIcon,
  MailAlertFeatureIcon,
  SparkleIcon,
  TargetFeatureIcon,
} from './components/Icons';
import { LeftPanelRings, RightCanvasRings } from './components/BackgroundRings';
import { LegalModal, type LegalModalType } from './components/LegalModal';
import { AlertsStep, type AlertsPreferencesData } from './components/AlertsStep';
import { AllSetStep } from './components/AllSetStep';
import { CelebrationCanvas } from './components/CelebrationCanvas';
import { ChoosePlanStep, type PlanId } from './components/ChoosePlanStep';
import { DashboardView } from './components/DashboardView';
import type { DetailsChanges } from './components/EditDetailsDialog';
import { JobPreferencesStep, type JobPreferencesData } from './components/JobPreferencesStep';
import { OnboardingSidebar } from './components/OnboardingSidebar';
import { PersonalDetailsCard, type UserProfileData } from './components/PersonalDetailsCard';
import {
  SkillsCompaniesStep,
  type ResumeFileData,
  type SkillsCompaniesData,
} from './components/SkillsCompaniesStep';
import { FirstPasswordCard, SetPasswordCard } from './components/SetPasswordCard';
import { SignInCard } from './components/SignInCard';
import { Toast } from './components/Toast';
import {
  allowedPath,
  isAdminPath,
  LAST_STEP,
  navigate,
  SET_PASSWORD_PATH,
  stepFromPath,
  stepPath,
  usePath,
} from './lib/navigation';
import {
  deleteOnboarding,
  getMaxCompletedStep,
  loadOnboarding,
  saveOnboarding,
} from './lib/onboarding';
import { hasSkippedPassword, skipPassword } from './lib/password';
import { loadTheme, saveTheme, type Theme } from './lib/theme';

// The admin dashboard shows sample data and does not check the admin role yet, so it exists only in
// local development. Vite replaces `import.meta.env.DEV` with false in a production build, which
// leaves the file out.
const AdminDashboardView = import.meta.env.DEV
  ? lazy(() => import('./components/AdminDashboardView'))
  : null;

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
    title: 'Email & WhatsApp alerts',
    description: 'Instant pings when a role matches you',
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
  primaryRole: 'Full Stack Developer',
  secondaryRole: 'Backend Developer',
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

// Used by the development-only button on the sign-in screen. Has no session in the API.
const SAMPLE_USER = { email: 'sample@example.com', fullName: 'Sample User' };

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
  // The user as the API knows them. Null when signed out, and for the sample user.
  const [account, setAccount] = useState<CurrentUser | null>(null);
  // Just signed in with Google and still without a password, so offer to set one.
  const [passwordOffer, setPasswordOffer] = useState<CurrentUser | null>(null);
  const [theme, setTheme] = useState<Theme>(loadTheme);
  const [profile, setProfile] = useState<UserProfileData>(EMPTY_PROFILE);
  const [jobPreferences, setJobPreferences] = useState<JobPreferencesData>(DEFAULT_PREFERENCES);
  const [skillsCompanies, setSkillsCompanies] =
    useState<SkillsCompaniesData>(DEFAULT_SKILLS_COMPANIES);
  const [selectedPlan, setSelectedPlan] = useState<PlanId | null>(null);
  const [alertsEnabled, setAlertsEnabled] = useState(true);
  // Highest completed step; -1 means none. Controls which steps and pages open.
  const [maxCompletedStep, setMaxCompletedStep] = useState(-1);
  const [notice, setNotice] = useState<string | null>(null);
  const [legalModal, setLegalModal] = useState<LegalModalType>(null);
  const dismissRef = useRef<number | null>(null);

  // What to show comes from the address and from who is signed in. A signed-out user gets the
  // sign-in screen at any address, and goes on to that address afterwards.
  const showAdmin = AdminDashboardView !== null && isAdminPath(path);
  const isSignedIn = profile.email !== '';
  // An emailed link opens for everyone, also while someone is signed in.
  const showSetPassword = path === SET_PASSWORD_PATH;
  const showAuth = !isSignedIn || showSetPassword;
  const pagePath = !showAuth && !showAdmin ? allowedPath(path, maxCompletedStep) : path;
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

  // Fills in anything this user saved earlier in this browser, so they continue where they stopped.
  const handleSignedIn = (user: Pick<CurrentUser, 'email' | 'fullName'>) => {
    const saved = loadOnboarding(user.email);
    setProfile({
      ...EMPTY_PROFILE,
      fullName: user.fullName ?? '',
      ...saved?.profile,
      // The email always comes from the current sign-in, never from saved data.
      email: user.email,
    });
    setJobPreferences(saved?.preferences ?? DEFAULT_PREFERENCES);
    setSkillsCompanies(saved?.skillsCompanies ?? DEFAULT_SKILLS_COMPANIES);
    setSelectedPlan(saved?.selectedPlan ?? null);
    setAlertsEnabled(saved?.alertsEnabled ?? true);
    setMaxCompletedStep(getMaxCompletedStep(saved));
  };

  /** Opens the app for a user from the API. */
  const openAccount = (user: CurrentUser) => {
    setAccount(user);
    setPasswordOffer(null);
    handleSignedIn(user);
  };

  const handleSignInCard = (user: CurrentUser) => {
    if (user.hasPassword === false && !hasSkippedPassword(user.id)) setPasswordOffer(user);
    else openAccount(user);
  };

  const finishSessionCheck = useEffectEvent((user: CurrentUser | null) => {
    if (user) openAccount(user);
    setCheckingSession(false);
  });

  useEffect(() => {
    let ignore = false;
    void getCurrentUser().then((user) => {
      if (!ignore) finishSessionCheck(user);
    });
    return () => {
      ignore = true;
    };
  }, []);

  const goToStep = (next: number) => {
    if (next < 0 || next > LAST_STEP) return;
    navigate(stepPath(next));
  };

  const handlePersonalDetailsComplete = (completed: UserProfileData) => {
    // Suggest the current city as the first preferred location if none is chosen yet.
    const city = completed.city.trim();
    const preferences =
      jobPreferences.preferredLocations.length === 0 && city
        ? { ...jobPreferences, preferredLocations: [city] }
        : jobPreferences;
    setJobPreferences(preferences);

    if (!saveOnboarding(completed.email, { profile: completed, preferences })) {
      showNotification('Could not save your details in this browser. Try a smaller photo.');
    }
    setMaxCompletedStep((prev) => Math.max(prev, 0));
    goToStep(1);
  };

  const handleJobPreferencesComplete = (completed: JobPreferencesData) => {
    setJobPreferences(completed);
    if (!saveOnboarding(profile.email, { preferences: completed })) {
      showNotification('Could not save your preferences in this browser.');
    }
    setMaxCompletedStep((prev) => Math.max(prev, 1));
    goToStep(2);
  };

  const handleSkillsCompaniesComplete = (completed: SkillsCompaniesData) => {
    setSkillsCompanies(completed);
    if (!saveOnboarding(profile.email, { skillsCompanies: completed })) {
      showNotification('Could not save your skills in this browser.');
    }
    setMaxCompletedStep((prev) => Math.max(prev, 2));
    goToStep(3);
  };

  const handlePlanSelect = (plan: PlanId) => {
    setSelectedPlan(plan);
    if (!saveOnboarding(profile.email, { selectedPlan: plan })) {
      showNotification('Could not save your plan in this browser.');
    }
    setMaxCompletedStep((prev) => Math.max(prev, 3));
    goToStep(4);
  };

  const handleAlertsComplete = (alerts: AlertsPreferencesData) => {
    if (!saveOnboarding(profile.email, { alerts })) {
      showNotification('Could not save your alerts in this browser.');
    }
    setMaxCompletedStep(LAST_STEP);
    goToStep(LAST_STEP);
  };

  // Dashboard changes are saved straight away; there is no save button.
  const handleResumeChange = (resume: ResumeFileData | null) => {
    const updated = { ...skillsCompanies, resume };
    setSkillsCompanies(updated);
    if (!saveOnboarding(profile.email, { skillsCompanies: updated })) {
      showNotification('Could not save your resume in this browser.');
    }
  };

  const handleAlertsEnabledChange = (enabled: boolean) => {
    setAlertsEnabled(enabled);
    if (!saveOnboarding(profile.email, { alertsEnabled: enabled })) {
      showNotification('Could not save your alerts in this browser.');
    }
  };

  /** Ends the session and returns to the sign-in screen. Returns false if the API did not answer. */
  const handleSignOut = async (): Promise<boolean> => {
    // Leaving the screen while the session is still open would only look like signing out.
    if (profile.email !== SAMPLE_USER.email && !(await signOut())) {
      showNotification('Could not sign you out. Check your connection and try again.');
      return false;
    }
    setAccount(null);
    setProfile(EMPTY_PROFILE);
    setJobPreferences(DEFAULT_PREFERENCES);
    setSkillsCompanies(DEFAULT_SKILLS_COMPANIES);
    setSelectedPlan(null);
    setAlertsEnabled(true);
    navigate('/', { replace: true });
    return true;
  };

  // Saves one edited form from the dashboard's profile tab.
  const handleDetailsChange = (changes: DetailsChanges) => {
    if (changes.profile) setProfile(changes.profile);
    if (changes.preferences) setJobPreferences(changes.preferences);
    if (changes.skillsCompanies) setSkillsCompanies(changes.skillsCompanies);
    showNotification(
      saveOnboarding(profile.email, changes)
        ? 'Your changes are saved.'
        : changes.profile
          ? 'Could not save your details in this browser. Try a smaller photo.'
          : 'Could not save your changes in this browser.'
    );
  };

  // The answers are only in this browser. The account is in the API, which cannot delete it yet.
  const handleDeleteData = async () => {
    if (!(await handleSignOut())) return;
    showNotification(
      deleteOnboarding(profile.email)
        ? 'Your saved data is deleted from this browser.'
        : 'You are signed out, but your saved data could not be deleted from this browser.'
    );
  };

  const isCelebrating = onboardingStep === LAST_STEP;
  const firstName = profile.fullName.trim().split(/\s+/)[0] || '';

  if (AdminDashboardView && showAdmin) {
    return (
      <MotionConfig reducedMotion="user">
        <Suspense fallback={null}>
          <AdminDashboardView
            theme={theme}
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
          onAccountChange={setAccount}
          profile={profile}
          jobPreferences={jobPreferences}
          skillsCompanies={skillsCompanies}
          plan={selectedPlan ?? 'free'}
          alertsEnabled={alertsEnabled}
          onResumeChange={handleResumeChange}
          onAlertsEnabledChange={handleAlertsEnabledChange}
          onDetailsChange={handleDetailsChange}
          onDeleteData={handleDeleteData}
          onLogout={handleSignOut}
          onNotify={showNotification}
        />
        <Toast message={notice} onDismiss={() => setNotice(null)} />
      </MotionConfig>
    );
  }

  return (
    <MotionConfig reducedMotion="user">
      <div className="min-h-screen w-full flex flex-col lg:flex-row bg-[#140B21] text-white overflow-x-hidden">
        {/* Persistent Left Sidebar Panel */}
        <aside className="relative flex w-full shrink-0 flex-col justify-between overflow-hidden fletchwise-left-bg border-b border-white/[0.08] px-5 py-4 sm:px-8 sm:py-6 lg:min-h-screen lg:w-[27.4%] lg:min-w-[332px] lg:max-w-[420px] lg:border-r lg:border-b-0 lg:px-8 lg:py-7">
          <LeftPanelRings />

          {/* Persistent Brand Header */}
          <header className="relative z-10 flex items-center gap-2.5">
            <a
              href="#top"
              onClick={(e) => e.preventDefault()}
              className="group inline-flex items-center gap-2.5 rounded-lg focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF]"
            >
              <span className="inline-flex items-center justify-center drop-shadow-[0_0_12px_rgba(124,92,255,0.6)] transition-transform duration-150 group-hover:scale-105">
                <FletchwiseLogoIcon className="h-[28px] w-[28px] sm:h-[30px] sm:w-[30px]" />
              </span>
              <span className="text-[19px] sm:text-[21px] font-bold tracking-[-0.02em] text-white whitespace-nowrap">
                Fletchwise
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
                    <span>© 2026 Fletchwise</span>
                    <span aria-hidden="true" className="opacity-60">
                      ·
                    </span>
                    <button
                      type="button"
                      onClick={() => setLegalModal('terms')}
                      className="cursor-pointer transition-colors duration-150 hover:text-[#B9B0CE] focus-visible:outline-none focus-visible:text-white focus-visible:underline"
                    >
                      Terms
                    </button>
                    <span aria-hidden="true" className="opacity-60">
                      ·
                    </span>
                    <button
                      type="button"
                      onClick={() => setLegalModal('privacy')}
                      className="cursor-pointer transition-colors duration-150 hover:text-[#B9B0CE] focus-visible:outline-none focus-visible:text-white focus-visible:underline"
                    >
                      Privacy
                    </button>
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
        <main className="relative flex flex-1 flex-col items-center justify-center overflow-hidden fletchwise-right-bg px-4 py-8 sm:px-8 sm:py-10 lg:px-12">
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
                ) : showSetPassword ? (
                  <SetPasswordCard
                    onSignedIn={(user) => {
                      openAccount(user);
                      navigate('/', { replace: true });
                    }}
                    onGiveUp={() => navigate('/', { replace: true })}
                  />
                ) : passwordOffer ? (
                  <FirstPasswordCard
                    user={passwordOffer}
                    onDone={openAccount}
                    onSkip={() => {
                      skipPassword(passwordOffer.id);
                      openAccount(passwordOffer);
                    }}
                  />
                ) : (
                  <SignInCard
                    onSignedIn={handleSignInCard}
                    onUseSampleUser={() => handleSignedIn(SAMPLE_USER)}
                  />
                )}
              </motion.div>
            ) : (
              <motion.section
                key={`onboarding-step-${onboardingStep}`}
                aria-labelledby={STEP_HEADING_IDS[onboardingStep]}
                initial={{ opacity: 0, x: 12 * slide.direction }}
                animate={{ opacity: 1, x: 0 }}
                transition={{ duration: 0.14, ease: [0.22, 1, 0.36, 1] }}
                // The plan step has its own cards, so it goes straight on the background.
                className={
                  onboardingStep === 3
                    ? 'flex w-full justify-center'
                    : 'w-full max-w-[640px] rounded-[18px] bg-white px-5 py-6 shadow-[0_24px_60px_-14px_rgba(6,2,18,0.65)] sm:px-9 sm:py-8'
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
                    selectedPlan={selectedPlan}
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
                    onOpenDashboard={() => navigate('/dashboard')}
                  />
                )}
              </motion.section>
            )}
          </div>

          <Toast message={notice} onDismiss={() => setNotice(null)} />
        </main>

        <LegalModal type={legalModal} onClose={() => setLegalModal(null)} />
      </div>
    </MotionConfig>
  );
}
