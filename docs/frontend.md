# Frontend

The React app in `frontend/`: what is built, how it is organised, and what is still mocked. System flows are in [flows.md](flows.md).

## Stack

| Part | Choice |
|---|---|
| Framework | React 19 + TypeScript, built with Vite |
| Styling | Tailwind CSS 4, through `@tailwindcss/vite`. There is no `tailwind.config` file; the theme is in `src/index.css` |
| Animation | `motion` |
| Icons | `lucide-react`, plus our own icons in `src/components/Icons.tsx` |
| Font | Plus Jakarta Sans, and Playfair Display italic for the home quote, loaded from Google Fonts in `index.html` |
| Tests | Vitest + Testing Library, in jsdom |

## Screens

| Screen | Component | Status |
|---|---|---|
| Sign-in | `SignInCard` | Built, connected to the API. Google only |
| Unsubscribe | `UnsubscribeCard` | Built, connected to the API. Opens from the link in every email, for everyone, signed in or not |
| Policy pages | `LegalPage` | Built. `/legal/terms`, `/legal/privacy`, `/legal/refunds`, `/legal/contact`, for everyone, signed in or not. See [Policy pages](#policy-pages) |
| Onboarding 1: personal details | `PersonalDetailsCard`, `OnboardingSidebar` | Built, connected to the API |
| Onboarding 2: job preferences | `JobPreferencesStep` | Built, connected to the API |
| Onboarding 3: skills and companies | `SkillsCompaniesStep` | Built, connected to the API. The resume is [switched off](#switching-features-on) |
| Onboarding 4: choose plan | `ChoosePlanStep` | Built. Free, Pro or Premium; a paid plan is paid for after the last step, so nothing is saved here |
| Onboarding 5: alerts | `AlertsStep` | Built, connected to the API. Free plan options only |
| Onboarding 6: all set | `AllSetStep`, `CelebrationCanvas` | Built |
| Dashboard: home, jobs, saved | `DashboardView`, `DashboardSidebar`, `JobCard`, `JobFilterBar`, `JobDetailsModal` | Built, connected to the API. Shows the jobs the fetch worker stored |
| Dashboard: alerts, plan | `DashboardAlertsTab`, `DashboardPlanTab`, `CheckoutPage` | Built, connected to the API. A plan can be bought (our payment page, Razorpay for the payment) when its Razorpay plan id is set; otherwise "Coming soon" |
| Dashboard: resume | `DashboardResumeTab` | [Switched off](#switching-features-on). Not connected: the API cannot store a resume yet |
| Dashboard: profile | `DashboardProfileTab`, `EditDetailsDialog` | Built, connected to the API |
| Admin: health, catalog, users, plans and billing, activity log | `AdminDashboardView`, `AdminHealthTab`, `AdminCatalogTab`, `AdminCompanies`, `AdminRoles`, `AdminUsersTab`, `AdminBillingTab`, `AdminActivityTab` | Built, connected to the API. Admins only. Billing is "Coming soon" |
| Admin: insights | `AdminInsightsTab`, `AdminCharts` | Built, connected to the API. Admins only |
| Admin: settings | `AdminSettingsTab`, `AdminJobApis`, `AdminKeyAccess`, `AdminProfileLimits` | Built, connected to the API. Admins only |

### Page addresses

| Address | Page |
|---|---|
| `/onboarding/personal`, `preferences`, `skills`, `plan`, `alerts`, `done` | The six onboarding steps |
| `/unsubscribe?token=…` | Stop the alert emails, from the link in an email. Opens for everyone. The token is removed from the address once read |
| `/dashboard` | Dashboard home |
| `/dashboard/jobs`, `saved`, `resume`, `alerts`, `plan`, `profile` | The other dashboard tabs. `resume` opens Home while it is switched off |
| `/admin`, `/admin/catalog`, `users`, `billing`, `activity` | Admin tabs, for admins only. `/admin/catalog?filter=failing` opens the failing companies, `/admin/users?filter=failed-email` the users with a failed email |
| `/admin/insights` | Admin Insights |
| `/admin/settings` | Admin Settings: the job search APIs, and how much a user may enter in the profile. The old `/admin/limits` opens it too |

- **Where it lives.** `lib/navigation.ts`, without a router library. Use `navigate(path)` to open a page and `usePath()` to read the address. nginx and Vite return `index.html` for every address.
- **Reload.** While the session is checked, a page of the app (`isAppPath`) shows only a loading sign, not the sign-in screen.
- **Signed out.** Every address shows the sign-in screen, then opens that page after sign-in. Logout returns to `/`.
- **Not allowed yet.** A step opens once the one before it is complete, and the dashboard once all are. Other addresses lead to the step to continue with, or to the dashboard (`allowedPath`). An account that had already finished onboarding when it was opened (sign-in or reload) never gets an onboarding step again: an onboarding address in the browser, for example one kept from sign-up, opens the dashboard instead (`wasOnboarded` in `App.tsx`). A user who finishes onboarding in this visit still sees the All set step.
- **Continuing.** Each step saves its answers when it is completed, so a user who comes back, on any device, continues at the first step that is not done.

## Layout

```
frontend/
  index.html                 page title, meta tags, font, #root
  src/
    main.tsx                 mounts <App /> into #root
    App.tsx                  switches between sign-in, onboarding and the dashboard
    index.css                Tailwind import, theme, background animations
    api/client.ts            sends a request, turns errors into messages for the user
    api/auth.ts              API calls: sign in with Google, sign out
    api/dashboard.ts         API calls: dashboard, answers, alerts, saved jobs, deleting the account
    api/admin.ts             admin API calls: health, companies, roles, users, activity
    api/unsubscribe.ts       stops the alert emails with the token from an email link
    auth/google.ts           loads Google's script and draws its button
    lib/onboarding.ts        which onboarding step is done
    lib/photo.ts             makes a chosen photo small
    lib/phone.ts             takes the country code out of a typed phone number
    lib/timeAgo.ts           "2h ago"
    lib/theme.ts             light or dark choice (localStorage), shared dashboard styles
    lib/features.ts          features that can be switched on or off
    lib/resume.ts            resume file checks
    lib/jobFilters.ts        job search and filters
    lib/profileCompleteness.ts  profile score
    lib/download.ts          downloads data as a JSON or CSV file
    lib/adminActivity.ts     how an admin change is described, for example "Edited company Stripe"
    lib/navigation.ts        page addresses, and which page a user may open
    lib/chart.ts             chart colours, axis values, money and percentages
    lib/pagination.ts        page count and range for lists
    data/dashboardJobs.ts    what a job card shows, and SAMPLE jobs for tests
    data/alertOptions.ts     alert channels and times, and what Free includes
    data/plans.ts            the three plans: words in code, prices and limits from the dashboard (`usePlans`)
    data/roles.ts            SAMPLE roles for tests
    data/skillsAndCompanies.ts  skills, experience, company and qualification lists
    data/locations.ts        dial codes, Indian states, built-in cities, city search
    test/apiDashboard.ts     answers of the API for tests
    test/apiAdmin.ts         an admin API in memory, for tests
    components/
      SignInCard.tsx         sign-in with Google
      UnsubscribeCard.tsx    the page behind the unsubscribe link in every email
      OnboardingSidebar.tsx  onboarding progress
      PersonalDetailsCard.tsx  onboarding step 1
      JobPreferencesStep.tsx   onboarding step 2
      SkillsCompaniesStep.tsx  onboarding step 3
      ChoosePlanStep.tsx     onboarding step 4
      AlertsStep.tsx         onboarding step 5
      AllSetStep.tsx         onboarding step 6
      CelebrationCanvas.tsx  confetti behind step 6
      DashboardView.tsx      dashboard page and its tabs
      DashboardSidebar.tsx   dashboard navigation, plan, theme switch, admin, logout
      DashboardResumeTab.tsx  add, replace or remove the resume
      DashboardAlertsTab.tsx  pause alerts, see what the plan includes
      DashboardPlanTab.tsx   current plan and paid plans
      DashboardProfileTab.tsx  saved answers, data download, account deletion
      EditDetailsDialog.tsx  opens an onboarding form to edit saved answers
      AdminDashboardView.tsx  admin page: navigation between the tabs
      AdminHealthTab.tsx     counts, issues, fetch runs, recent activity
      AdminCatalogTab.tsx    switches between companies and roles
      AdminCompanies.tsx     company list and form
      AdminRoles.tsx         role list and keyword form
      AdminUsersTab.tsx      user list, details, plan, admin access, disabling
      OtpDialog.tsx          asks the API to email a code, then checks what the user types
      useOtpGate.tsx         hook: `require(purpose, title)` is true when the purpose is unlocked or the user just entered a right code
      AdminInsightsTab.tsx   revenue, emails, new jobs, fetch runs, top roles and companies
      AdminSettingsTab.tsx   the settings page: the two parts below
      AdminJobApis.tsx       job search APIs: switches, keys, searches per fetch, what is searched
      AdminKeyAccess.tsx     asks for the emailed code, then shows the saved keys
      AdminProfileLimits.tsx  the profile limits: skills, cities, dream companies
      AdminCharts.tsx        column chart and bar list
      AdminBillingTab.tsx    plans, their limits and users
      AdminActivityTab.tsx   all admin changes, with what changed
      AdminControls.tsx      search, filters, paging, switch, side panel, text field
      JobCard.tsx            one job in a list
      JobFilterBar.tsx       category, location, work mode and experience filters
      JobDetailsModal.tsx    job details dialog
      Dialog.tsx             modal dialog: focus, Escape, click outside
      UserAvatar.tsx         photo or initials
      Toast.tsx              short status message
      RoleSelect.tsx         searchable role list
      CityCombobox.tsx       city search, one city
      MultiCityCombobox.tsx  city search, several cities
      LegalPage.tsx          the four policy pages (terms, privacy, refunds, contact)
      BackgroundRings.tsx    animated backgrounds
      Icons.tsx              logo and feature icons
```

`src/pages` is an empty placeholder.

## API calls

| When | Calls |
|---|---|
| Opening or reloading the app | 1: `GET /api/dashboard`. Without a session it answers 401, and the sign-in screen shows |
| Signing in | 1: the answer is the whole dashboard |
| Switching tabs, searching, filtering, opening a job | 0 |
| "Show more jobs" or "Show more matching jobs" | 1: `GET /api/jobs`, the next 100 |
| Completing an onboarding step, or saving a form in the profile tab | 1: `PUT /api/me/details` with only that part. The answer is the new dashboard |
| Saving a job, marking it as applied, pausing alerts | 1 each, with an empty answer |
| "Load new jobs" button, or coming back to the tab after more than 2 minutes | 1: `GET /api/dashboard` again. The jobs, recent alerts, alert switch, plan and billing are replaced, so a plan paid for meanwhile shows; open forms are left alone |
| Admin pages | Their own calls, see [Admin dashboard](#admin-dashboard) |

- **Where it lives.** `App.tsx` holds the data and makes the calls; the screens get it as props. `api/dashboard.ts` is the only place that knows the form of the API's answers.
- **Forms** stay open until the API has saved them. If that fails, the user sees why and keeps the input.
- **Small changes** show at once. They are sent one after the other, and taken back if the API refuses them.
- **In development** the browser shows `GET /api/dashboard` twice, because React's strict mode runs effects twice. A production build sends it once.

## Sign-in

Google is the only way to sign in. The first sign-in also creates the account.

1. On load, `App` asks `GET /api/dashboard`, which also tells whether there is still a session. If so, the sign-in screen is skipped.
2. Otherwise `SignInCard` shows Google's button. Google returns an ID token.
3. The token goes to `POST /api/auth/google`. The API sets the session cookie, which scripts cannot read, so the frontend stores no token.
4. "Log out" and "Switch account" call `POST /api/auth/logout`. If that fails, the user stays on the page and sees a message, because the session is still open.

- **Client id.** `VITE_GOOGLE_CLIENT_ID`, the same id as the API's `Google__ClientId`. It is public. Vite builds it into the page, so a new id needs a new build. Docker takes it from the root `.env`; for `npm run dev`, copy `frontend/.env.example` to `frontend/.env.local`. Without it Google draws no button, so the card shows a greyed-out "Sign in with Google" button and says that sign-in is not set up. How to get one: [backend-architecture.md](backend-architecture.md#sign-in).
- **The button is Google's.** Google does not give an ID token to a custom button, so its look can only be changed a little.
- **API errors.** The messages for 400, 401, 403, 404, 409, 429, 502 and 503 come from the API (502 is the API's own answer when Razorpay cannot be reached; a 502 page from nginx has no message and gets the general one). Anything else shows a general message.

## Switching features on

| Setting | Default | Shows |
|---|---|---|
| `VITE_RESUME_ENABLED` | `false` | Resume upload in onboarding step 3, the Resume tab and profile card, the resume part of the profile score, and "Resume fit insights" in the Premium plan |

- **To switch it on,** set it to `true`. In Docker: in the root `.env`, then `docker compose up --build`. For `npm run dev`: in `frontend/.env.local`, then restart.
- **Build time.** Vite builds the value into the page, so every user gets the same setting, and a change needs a new build.
- **In code,** ask `isResumeEnabled()` in `lib/features.ts`. Add new switches there. Tests run with it off; a test that needs it calls `vi.stubEnv('VITE_RESUME_ENABLED', 'true')`.
- **Profile scores change with it.** Without the resume's 15 points the rest is scaled up, so the same profile can show 71% with resumes off and 60% with them on. Mention this in the release notes when switching it.
- **Saved details.** Switching it off hides a resume that was added before, but does not delete its details.

## Policy pages

Razorpay checks, before it allows live payments, that the site has terms, a privacy policy, a cancellation and refund policy and contact details, each at its own address. `LegalPage` shows them at `/legal/<page>` (`LEGAL_PAGES` in `lib/navigation.ts`), in the same place as the sign-in card, for everyone. The sign-in screen's footer links all four (Terms, Privacy, Refunds, Contact), and the payment page links the terms and the refund policy.

- **Wording.** Written from what the app does: Google sign-in, the data stored, Brevo and Razorpay, the one session cookie, cancelling at the end of the paid period, and the payment page's rule that a started period is not refunded. Payments taken in error are refunded within 7 working days. Change `POLICIES_UPDATED` in `LegalPage.tsx` with every change of wording.
- **Business details.** `lib/business.ts` reads `VITE_BUSINESS_NAME`, `VITE_BUSINESS_EMAIL`, `VITE_BUSINESS_PHONE` and `VITE_BUSINESS_ADDRESS`, built into the page. In Docker they come from `Business__Name`, `Business__Email`, `Business__Phone` and `Business__Address` in the root `.env`. A value that is not set is left out; the name falls back to "Fletchwisee".

## Personal details step

| Field | Required | Validation |
|---|---|---|
| Full name | Yes | Not empty |
| Email | Read-only | From signing in. Google or the emailed link has verified it |
| Mobile number and country code | Yes | At least 7 digits, and at most 15 with the country code. A code typed with the number ("+91 98490 12345") is taken out and chooses the country (`lib/phone.ts`) |
| On WhatsApp | No | On by default |
| Current city | Yes | Not empty; free text is accepted |
| LinkedIn URL | No | An address on `linkedin.com`, or a plain profile name |
| Photo | No | Any image the browser can open. It is cut to a square of 192 pixels before it is saved, because it is loaded with every dashboard |

**City search uses outside services.** From 2 characters on, the typed text is sent to Photon (`photon.komoot.io`), and to Open-Meteo (`geocoding-api.open-meteo.com`) when Photon finds few places. If both fail, the built-in list in `data/locations.ts` still works.

**Date of birth.** The plan asks for it, but this screen does not, and nothing uses it.

## Job preferences step

| Field | Required | Rules |
|---|---|---|
| Primary role | Yes | One role |
| Secondary role | No | Cannot be the same as the primary role |
| Work mode | Yes | One or more of Remote, Hybrid, Onsite |
| Preferred locations | With Hybrid or Onsite | 1 to the admins' limit (2 by default). Hidden, and cleared on Next, when only Remote is chosen |

A new user starts with Full Stack Engineer, Backend Engineer and Hybrid already selected, and the current city from step 1 as the first location. City search uses the same outside services as step 1.

**Roles come from the database.** The list is sent with the dashboard, and shows the active rows of the `roles` table. Jobs are matched on these.

## Skills and companies step

| Field | Required | Rules |
|---|---|---|
| Top skills | Yes | The admins' range (3 to 6 by default). Pick from the list or type your own; one still in the box on Next is added, also for dream companies |
| Experience | Yes | A range, or exact years up to 50 with one decimal place |
| Company types | Yes | At least 2 of Startup, GCC, Product-based, Service-based |
| Dream companies | No | Up to the admins' limit (20 by default). Pick from the list or type your own. A counter shows how many are used |
| Highest qualification | Yes | One from the list |
| Resume, when switched on | No | PDF, DOC or DOCX, up to 5 MB, checked by file name and size only |

A new user starts with sample answers from the design already filled in for everything except the resume.

**The resume file is not kept.** It is checked, and its name and size show until the page is reloaded.

**Experience** is saved as chosen, for example `1–3 yrs`, and its lower end as a whole number of years. Dream companies, qualification and experience are not used for matching jobs yet.

## Choose plan step

| Plan | Price | Can be chosen |
|---|---|---|
| Free | ₹0 | Yes |
| Pro | ₹399 a month (from the `plans` table) | "Choose Pro", when `billing.availablePlans` has it; otherwise "Not available yet" |
| Premium | ₹799 a month (from the `plans` table) | "Choose Premium", the same way |

**A paid plan is paid for after onboarding.** Choosing Pro or Premium only records the wish (App state `planChoice`, also kept in `sessionStorage` under `fletchwisee.planChoice` so a reload keeps it). Every account finishes onboarding on Free. On the All set step the button reads "Continue to pay for Pro" and opens `/dashboard/plan` with that plan's payment page already open (`DashboardPlanTab` `checkoutPlan`, used once). Closing it without paying leaves the user on Free; they can pay later from the Plan tab. Nothing is sent to the API for this step.

Prices and limits come from the `plans` table (see [schema.md](schema.md#1-plans)): every dashboard answer carries `billing.plans`, `readDashboard` hands them to `data/plans.ts`, and this step, the plan tab, the payment page and the admin billing tab read them with `usePlans()`. Changing a price or limit in the table is all it takes; the screens follow on the next dashboard answer. `data/plans.ts` holds only the words (tagline, period, extra features) and the values used before the first answer, which no screen shows before sign-in. The limit features ("1 alert / day", "3 jobs per email", "All matching jobs", "On-demand alerts") are written from the numbers. A feature with `needsResume` shows only while resumes are switched on.


## Alerts step

| | Free plan | Coming soon |
|---|---|---|
| Channel | Email | WhatsApp, SMS |
| Time | Morning, 7:30 AM | Afternoon 1:30 PM, Evening 6:30 PM |

Only the Free plan can be chosen, so there is nothing to change on this screen yet. Finishing it saves the morning slot and completes the onboarding. The times shown here must match `SlotTimes` in the API's `ProfileWriter`.

## All set step

Shows the chosen role, work mode, locations and plan, and the time of the first alert. The plan badge is the plan the account has now (Free until a payment goes through). With a paid plan chosen, the button is "Continue to pay for …" and a note says Free alerts run until the payment goes through.

## Dashboard

| Tab | Shows |
|---|---|
| Home | Greeting with a thought for the day, the 4 best matching jobs ("See all matches" opens Jobs), "Beyond your search" with 3 other jobs ("See more in Jobs"), profile completeness and the "Filter jobs" card |
| Jobs | All matching jobs, with the same filters. Below them "Beyond your search": every other open job of the last 30 days, the user's roles first |
| Saved | Two lists: saved jobs and applied jobs |
| Resume, when switched on | The resume's name and size, with upload, replace and remove. The skills from onboarding. Tailoring is "Coming soon" |
| Alerts | A switch to pause alerts (an unsubscribed user is told that this is why it is off), the channel (email only), the alert times and the last 5 emails that were sent. Free shows its one time (morning) fixed. A plan with more times a day (`alertsPerDay` from `usePlans()`) chooses them: each time is a checkbox, saved at once through `PUT /api/me/details` (`alertSlots`, earliest first), "N of M chosen" shows the count, the last time cannot be switched off (pause alerts instead) and no more than the plan allows can be switched on. The times shown come from the dashboard's `alertSlots`. Below them, "Send me new jobs now" asks for an on-demand email (`POST /api/me/alerts/now`) on a plan with `onDemand` (Premium), and shows the API's message or refusal; it is switched off on other plans, while alerts are paused and while a request is queued. While one is queued (the dashboard's `onDemandPending`, also set at once after a successful request), Recent alerts shows a note that the email is on its way, because the email is listed only once it is sent, which can take a few minutes. An on-demand email is listed as "On-demand email". The on-demand part is its own card with three steps (asked, prepared, sent), how many are left today and when the last one was sent |
| Plan | The three plans, with the current one marked, and a Monthly / Yearly switch when the dashboard's `billing.availableYearlyPlans` has any plan (yearly is `billing.yearlyPriceMonths` months of the monthly price; a plan with no yearly id says "Monthly only for now"). Below them the AutoPay box with the next payment. "Upgrade" opens our payment page for a plan that can be bought, the renewal date, and cancelling, also while a failed renewal is being retried. A lower plan than the current one reads "Included in your plan"; others are "Coming soon" |
| Profile | One page: photo, name, role, contact details and how complete the profile is, then what the user looks for, skills and companies as tags. Beside them the plan, alerts, "Download my data" and "Delete account" |

- **New jobs.** The fetch worker adds jobs three times a day. They show up when the user clicks the refresh button next to the search box (it says how many are new), or comes back to the browser tab after more than 2 minutes. There is no polling while the tab stays open. A refresh waits for saved and applied marks that are still being sent, and is dropped if a mark changes while it loads, so it never undoes a click.
- **Jobs.** The newest 100 that match the preferences. If there are more, the count shows "100+". The API decides which jobs match; see [backend-architecture.md](backend-architecture.md#dashboard-and-profile).
- **Labels.** Each job card says "Matches you" or "Beyond your search". Only the first kind is emailed. Home shows no count of matched jobs.
- **Job card** (`components/JobCard.tsx`). One style everywhere: the company logo, the title, the company, the location in a highlighted pill, the work mode, the age, the match and the buttons. A click anywhere on the card opens the job details; the buttons inside still do their own thing.
- **Company logos** (`lib/companyLogo.ts`, `lib/knownCompanies.ts`, `components/CompanyLogo.tsx`). Nothing is stored. The order: the company's website from the Catalog (`companyWebsite`); else the website of a well-known company found by its name, without "Pvt Ltd" and the like (`knownCompanies.ts`: about 230 names such as Siemens, Siemens Healthineers, NVIDIA, the Indian IT and product companies, banks and every starter company; the longest name wins, and names that are ordinary words such as Apple or Target count only as the whole name); else the Workday tenant of the link to apply (`nvidia.wd5.myworkdayjobs.com`) looked up in the same list; else the domain of the link to apply, unless it is a job board or ATS; else, with Brandfetch on, the company's name is searched at Brandfetch. To be sure of a company's logo, enter its website in Admin > Catalog.
- **Brandfetch** (`VITE_BRANDFETCH_CLIENT_ID`, from `Brandfetch__ClientId` in the root `.env`; free at brandfetch.com/developers, 1,000,000 logos and 500,000 name searches a month, no credit line needed). The client id is public. With it, logos come from `https://cdn.brandfetch.io/domain/<domain>/w/128/h/128/fallback/404/icon.png?c=<id>`, and a company with no known website is looked up by name with the Brand Search API (`https://api.brandfetch.io/v2/search/<name>?c=<id>`), from the user's browser, as Brandfetch asks. A search is made only when the card is on the screen, at most 3 at once, once per company and page, and its answer is kept only in the page's memory, never stored; a match counts only when its name is the company's name or the start of it, so another company's logo is not shown. The logo image sends the site's address as referrer, which Brandfetch requires. Without the id, logos come from Google's public site icons (`https://www.google.com/s2/favicons?domain=…&sz=128`, no referrer), and there is no name search. Either service sees the company names or domains a user looks at. When there is no logo (404, an error, or a Google icon under 32 pixels) the initials show.
- **Greeting and quote** (`lib/dailyThought.ts`). "Good morning", "Good afternoon" or "Good evening" (before 12, before 5 pm, after) in the browser's time, and a quote with its author: 36 quotes, a different one each morning, afternoon and evening, all changing every day. Shown in Playfair Display italic (`font-quote`, loaded in `index.html`). The page checks the time every minute, so both change while it stays open.
- **Filter jobs card** (`components/HomeFilterCard.tsx`, `lib/jobFilters.ts`). Work mode, posted in the last 24 hours, 48 hours or 7 days, sort by best match or newest, company type and location. It filters the same jobs as the search box and stays in place on Jobs. Hidden while there are no jobs.
- **Phone layout** (below 1024 pixels). A top bar with the logo, a search button (it moves to the search box) and the user's photo (it opens Profile); a bottom bar with Home, Jobs, Saved, Alerts and More. More opens a sheet with the other tabs, Admin, the theme switch and Log out.
- **Saved and applied jobs** stay in their lists when they no longer match, for example after a change of role.
- **Parts a job may not have.** Match score, salary, skills and experience are not in the API data yet, so cards and filters leave them out. A filter offers only values that at least one job has.
- **No made-up jobs.** The app shows only jobs from the API. The 12 sample jobs in `data/dashboardJobs.ts` are test data.
- **Applying.** "View and apply" opens the company's page in a new tab. "Mark applied" only records it; nothing is sent to the company.
- **Search and filters.** They look through the loaded jobs, so only what is loaded so far; "Show more jobs" loads the next 100. They combine, and stay in place between Home and Jobs. Searching from any other tab opens Jobs.
- **Profile completeness.** Worked out from the onboarding answers in `lib/profileCompleteness.ts`: 45 to start with, up to 100. The resume adds the most, 15. While it is switched off, the other answers are scaled up so that 100 can still be reached.
- **Resume.** Same file checks as onboarding, from `lib/resume.ts`. As there, the file itself is not kept.
- **Pausing alerts.** The switch changes `users.alerts_enabled`, which the fetch and prepare workers check (see [flows.md](flows.md#changing-a-slot-time-or-pausing-alerts)). A user who unsubscribed from an email sees the switch off; switching it on resubscribes them.
- **Unsubscribing.** The link in every email opens `/unsubscribe`, which asks for one click before it calls the API, because mail scanners open links on their own. It needs no sign-in. Afterwards it asks, optionally, why the user is leaving (a reason and a note of up to 500 characters, `POST /api/unsubscribe/reason`), and offers "Turn alerts back on" (`POST /api/unsubscribe/undo`). Mail apps can also unsubscribe directly through the email's `List-Unsubscribe` header.
- **Recent alerts.** From `email_deliveries`. Empty until the workers send the first email.
- **Saving.** Saved jobs and the alert switch are saved at once; there is no save button.
- **Editing answers.** The Edit buttons of the profile open the onboarding forms for steps 1 to 3 in a dialog, so the rules are the same in both places. The dialog closes only with Cancel or Save, so a stray click does not lose edits. The sign-in email cannot be changed.
- **Downloading data.** Makes `fletchwisee-data.json` in the browser with the profile, answers, plan and alert setting. It never includes the resume file.
- **Deleting the account.** After a confirmation, which says that a paid plan ends without a refund for the current month, the API ends the plan at Razorpay, deletes the user with everything that belongs to it, and the user is signed out. This cannot be undone. If Razorpay cannot be reached, the API's reason is shown and nothing is deleted.
- **Theme.** Light or dark, chosen with the two-button switch `components/ThemeSwitch.tsx` (in the sidebar, the phone's More sheet and the admin pages), saved in localStorage under `fletchwisee_theme_v1`. Sign-in and onboarding are always dark.

## Admin dashboard

Open `/admin`, or the "Admin" button in the dashboard's sidebar. "User view" returns to the user's own pages.

**Only for admins.** `App.tsx` opens it when the dashboard's `user.role` is `admin`; anyone else who opens `/admin` gets their own pages. This only decides what to show: every admin call of the API checks the role again. To make someone an admin, put their email in `Admin__Emails` and let them sign in.

**Loaded only when needed.** The admin page is a separate file (about 18 KB gzipped) that the browser fetches when an admin opens it, so other users never download it.

| Tab | Shows | Data |
|---|---|---|
| Health | A bell with the number of things that need attention (it rings while there are any; reduced motion turns that off) that opens the list. Tiles for users, paid users, emails in the chosen period and the daily limit and the last fetch run, each with a small line of the last 30 days. Charts of alert emails sent in the last 14 days and new users per day in the last 30 days, and users by plan as one bar. Then what needs attention, the last 10 fetch runs, the alerts emailed to admins in the period (at most 10), the last 5 admin changes. A failed run's details have "Run the … fetch again" | `GET /api/admin/health?days=1, 7 or 30`, `GET /api/admin/insights?days=30`, `POST /api/admin/fetch-runs` |
| Catalog: companies | Search, filters (type, failing, inactive, from job APIs), pages of 10, add, edit, the job board (Greenhouse, Lever, Ashby, SmartRecruiters or Workday) with its slug, and for Workday the host, tenant and site, a switch to stop fetching, checking the board, resetting the failure count, deleting | `/api/admin/companies`, `/api/admin/company-types` |
| Catalog: roles | Search, add, edit the title keywords, switch a role off, match recent jobs again, delete. Shows followers and the jobs matched in the last 24 hours | `/api/admin/roles` |
| Plans & billing | The three plans, their limits and number of users. Below them every payment, newest first, 20 a page, filtered by captured or to review; a payment matched to no user shows the payer's email. "Where each payment goes": for each paid plan, monthly and yearly, the price, GST (CGST and SGST), Razorpay's fee and what is kept. Read-only | `usePlans()` (the `plans` table, through the dashboard), the user counts from the health report, `/api/admin/payments` and `/api/admin/payments/split` |
| Users | Search, filters (plan, status, admins, failed email), pages of 10, and a panel with preferences, alert times and the last 10 emails. The plan can be changed, admin access given or taken, and the user disabled (after asking; a paid plan then stops renewing) or enabled. "Make admin", "Remove admin" and "Disable user" first ask for a code emailed to the admin ([Confirmation code dialog](#confirmation-code-dialog)). A failed email has "Send again". "Download all users" chooses the columns and, after an emailed code, downloads an Excel file | `/api/admin/users`, `GET /api/admin/users/export?columns=…`, `POST /api/admin/emails/{id}/resend`, `/api/otp/status`, `/send`, `/verify` |
| Activity log | Every admin change, newest first, 20 a page, filtered by companies, roles, users or job APIs. Opening one shows the fields that changed, before and after | `/api/admin/activity` |
| Insights | For 7, 14 or 30 days: revenue, paid users, payments to review, emails delivered, bounced or spam, average send delay, successful fetch runs, sign-ups; charts of revenue, emails and new jobs by day; the fetch runs of each slot; the top roles and companies. "Export CSV" downloads the days | `GET /api/admin/insights?days=7, 14 or 30` |
| Settings: job search APIs | A card for Adzuna, Google Jobs, JSearch and Bright Data: on or off, the keys, searches per run (with how many that is a day), the monthly limit, "X of Y this month" with an estimate of the month, "Use the defaults", "Test", "Remove keys", and what the last fetch did. A list with a switch for each kind of job board. Beside it what is searched: words and places as tags (Enter or a comma adds one, × removes it), countries as chips, the number of searches this makes, age of the jobs, days to keep a job | `GET` and `PUT /api/admin/job-search`, `PUT /api/admin/job-apis/{code}`, `POST /api/admin/job-apis/{code}/test`, `POST /api/admin/job-apis/keys/code` and `/keys` |
| Settings: profile limits | Four numbers: fewest and most top skills, most preferred cities, most dream companies. Each shows its default and range; "Use the defaults" fills them in, and Save stays off until every value is in range and something changed. Saved answers of users are not touched | `GET` and `PUT /api/admin/limits` |

- **API calls.** Each tab loads its own data when it opens: Health 1 call (and 1 more for another period), the company list 1 call per page, filter or search (after 300 ms without typing), the company types once, roles 1 call, billing 1 call, the user list 1 call per page, filter or search, a user's panel 1 call, the activity log 1 call per page or filter, Insights 1 call per period. Saving makes 1 call and puts the answer in place, without reloading the list. Adding or deleting a company loads the page again. In development the browser shows the first call twice, because of React's strict mode.
- **Checks.** The forms check what they can at once (a name, the slug's form, a web address). The API checks again, and also that a name or slug is not taken; its message shows in the form, which stays open.
- **Needs attention** shows the API's list as it is. A failing company has "Open", which shows the failing companies; a failed or stuck fetch run has "View".
- **Deleting a company** asks first, because its jobs go too, also from the users' saved lists. Setting it to inactive is the usual way to stop it. A role that users follow cannot be deleted; the API says so, and the form shows it.
- **Settings layout.** On a laptop (from 1280 pixels wide) nearly everything fits one screen: the four API cards in one row, then what is searched, the job boards and the profile limits in the second. The explanation of a field shows when the mouse is over it.
- **Viewing the keys.** "View and edit keys" and "Copy all keys" first email 6 digits to the admin's own address. With the code the fields of the cards hold the saved keys as plain text, to edit and save, and "Copy all keys" then copies them. They hide after 5 minutes; they are kept only in the page's memory.
- **Job search APIs.** Without a code a saved key is not sent back: the field shows only that one is saved, with its last 4 characters. An empty field keeps the saved key; typing replaces it; "Remove keys" takes it away. "Test" makes one real search, which counts for the account, and says how many jobs came back and how many fit a role. Changes count from the next fetch.
- **Monthly limit.** The estimate is searches per run × 3 runs × 30 days. When it is over the limit, the card warns before saving. An empty limit means none. "Use the defaults" fills in both numbers; Save stores them.
- **Bright Data** needs only an API key. The zone is optional; without one `serp_api1` is used.
- **Companies from the APIs** have a "From a job API" mark in the Catalog and no slug. Choosing a job board in the form gives them one; the fetch worker does the same by itself when a link to apply shows the board. They start with the type Other, so their jobs go to all users; giving them a type narrows that.
- **Job sources are never named to users.** No user page, job card or job details says where a job was found (Adzuna, JSearch, Google Jobs, Bright Data or a job board), by decision of the owner (23 December 2026). The dashboard API does not even send it. Only these admin pages name them.
- **Limits.** The profile limits set how much a user may enter in the profile. The forms read the numbers from the dashboard (`useProfileLimits()` in `data/limits.ts`, filled by `readDashboard`), so a change shows on the user's next load, and the API checks them again on every save. The step texts, counters ("3/6", "2/20") and the point where the search box disappears follow the numbers.
- **Saving a role's keywords** matches the jobs of the last 48 hours again, and the message says how many matches were added and removed.
- **Activity lines** read like "Edited company Stripe" or "Changed the plan of Ravi Kumar to pro" (`lib/adminActivity.ts`). The name is the one at the time of the change, so deleted things keep theirs.
- **Users.** Changing a plan here gives it without a payment (Razorpay is not involved); a smaller plan switches off the later alert times. A disabled user is signed out at their next request and gets no more emails. An admin cannot take away their own access or disable themselves (on their own row "Remove admin" and "Disable user" are switched off, with a note, and the API refuses too), and an address in `Admin__Emails` keeps its admin access (the API explains why). Phone numbers are not shown in the admin pages; only the users download has them, after an emailed code.
- **Insights days** are days in `Fetch:TimeZone` (India), so an email at 7:30 in the morning counts on that day. Revenue counts captured payments only; a payment that was not applied to a plan shows under "Payments to review".
- **Charts** (Insights). Plain HTML, no chart library. Each has a "Table" button with every value. Colours come from `SERIES_COLORS` in `lib/chart.ts`; blue and violet must not sit next to each other, because people with red-green colour blindness cannot tell them apart.

- **Users download.** An `.xlsx` file, `fletchwisee-users-<date>.xlsx`, with the name and email always and the chosen groups: mobile, plan, dates, preferences, alerts, unsubscribe reason, feedback. It needs the `users_export` code; the activity log records who downloaded it, the columns and the number of rows, never the data.
- **Where each payment goes.** GST is shown only while `Billing__Gstin` is set; otherwise all of a payment is the taxable value. The fee is `Billing__RazorpayFeeInr`. The numbers are worked out by the API.

- **Repair actions.** "Run the morning fetch again" starts the fetch of that slot in the background; it is refused, with the reason, before the slot's time, after it worked today, or while a fetch runs. "Send again" on a failed email has the workers prepare a fresh email for that slot within a few minutes, with the jobs of the failed one and any newer ones; it is refused when the user is disabled, unsubscribed or paused, or already has today's email for that slot. Both show in the activity log.

## Confirmation code dialog

For actions that need a code emailed to the signed-in user first (today: Make admin, Remove admin, Disable user and Download all users in the admin Users panel). The rules, the flow and the list of purposes are in [backend-architecture.md](backend-architecture.md#confirmation-codes-otp); this is the app side.

| Part | File | What it does |
|---|---|---|
| The purposes | `OTP` in `src/api/otp.ts` | The same names as `OtpPurposes` in the API. Add a new one here and there |
| The calls | `src/api/otp.ts` | `otpStatus(purpose)`, `sendOtp(purpose)`, `verifyOtp(challengeId, code)` |
| The dialog | `components/OtpDialog.tsx` | Sends the code when it opens (once, also in strict mode), shows the masked address, a 6 digit field, "Send again" (after 60 seconds), Cancel and Confirm. A wrong code says how many tries are left; errors from the API (too many codes, email not set up) show in the dialog. It does not close on Escape or a click outside |
| The gate | `components/useOtpGate.tsx` | `const otp = useOtpGate()`; `if (!(await otp.require(OTP.userDisable, 'Disable this user'))) return;`; render `{otp.dialog}` once. `require` asks `GET /api/otp/status` first and opens the dialog only when the purpose is not unlocked, so a second disable within 15 minutes needs no code |
| The error code | `ApiError.code` in `api/client.ts`, `errorCode(error)` | The API sends `code: "otp_required"` with its 403. The app does not depend on it (it asks first), but it is there for the next screen that needs to tell the case apart |

- **The server decides.** The dialog only collects the code; `PUT /api/admin/users/{id}` checks the flag itself. If the flag ended between the dialog and the call, the admin sees the API's message ("Confirm with the code we email you to do this.") and tries again, which opens the dialog.
- **Adding a purpose in the app:** add it to `OTP`, then use the gate in the handler of the button. Nothing else changes: no new component, call or route.
- **Strict mode.** In `npm run dev` effects run twice; the dialog guards with a ref so only one email is sent.
- **Styling.** Uses `Dialog` (white, like the other admin dialogs).

## Payment page

`CheckoutPage` (opened from the Plan tab, no address of its own) is our own page for buying a plan: logo, the plan and its price, the account, the renewal and refund terms, and "Pay securely". Razorpay's window draws the card or UPI form (`lib/razorpay.ts`), so no payment details pass through us.

- **Calls.** `POST /api/billing/subscribe` when the user presses Pay, then Razorpay's window. After it says "paid" the page shows "Confirming your payment" and asks `GET /api/dashboard` every 2 seconds, up to 90 seconds, until the plan has changed. The plan changes through the webhook, never because the browser says so. After 90 seconds it tells the user the plan will switch on within minutes and gives the business email (`Business__Email`).
- **Cancelling** is on the current plan's card, after a confirmation: `POST /api/billing/cancel`. The plan stays to the end of the period.
- **Which plans.** The dashboard's `billing.availablePlans` decides, and `billing.availableYearlyPlans` for yearly. A yearly plan shows its price "/ year" and is sent as `period: "yearly"`. AutoPay is always on: Razorpay takes each payment and tells the user before it. A plan without a Razorpay plan id is "Coming soon".
- **Outside script.** `https://checkout.razorpay.com/v1/checkout.js`, loaded once when the user presses Pay.
- **Logo.** `FletchwiseeLogoIcon` in `components/Icons.tsx`; no image file.

## Security headers

nginx adds these to every answer, pages and API alike. They are in `frontend/security-headers.conf`, which every `location` in `nginx.conf` includes, because nginx drops outer `add_header` lines in a location that has its own.

| Header | Value and why |
|---|---|
| `Content-Security-Policy` | Only our own scripts run, plus Google sign-in (`accounts.google.com/gsi`) and Razorpay checkout (`*.razorpay.com`). Fonts come from Google Fonts. The city search may call Photon and Open-Meteo (`connect-src`); without them the browser would block it and only the built-in cities would show. The logo name search calls `api.brandfetch.io` (`connect-src`). Any https image is allowed, for Google profile photos and company logos. `style-src` allows inline styles, which React uses. `frame-ancestors 'none'`: no site may frame ours |
| `X-Frame-Options` | `DENY`, the same for older browsers |
| `X-Content-Type-Options` | `nosniff` |
| `Referrer-Policy` | `strict-origin-when-cross-origin`: other sites never see a path such as an unsubscribe link |
| `Permissions-Policy` | No camera, microphone or location |
| `Cross-Origin-Opener-Policy` | `same-origin-allow-popups`, so the Google sign-in pop-up can still answer |
| `Strict-Transport-Security` | One year. Browsers ignore it on plain HTTP, so local runs are not affected. It leaves out `includeSubDomains` and `preload`; add them only once every subdomain serves HTTPS |

**Adding an outside service.** A new script, font, frame or API on another site is blocked until its address is added to the policy. The browser console names what was blocked.

**Caching.** Files under `/assets/` have a hash in their name, so they are kept for a year (`immutable`). `index.html` is `no-cache`, so a new release shows on the next visit. `server_tokens off` hides the nginx version.

## Mocked parts: replace before any deployment

The signed-out pages, onboarding and the user dashboard use the API. What is left:

| Mock | What it does now | Replace with |
|---|---|---|
| Resume upload, switched off | Shows the file's name until the page is reloaded | Upload to the API, which must check the file type itself |

## Tests

Run `npm test` in `frontend/`. CI runs lint, tests and the build on every pull request.

| File | Covers |
|---|---|
| `src/App.test.tsx` | Signing in with Google, sign-in errors, opening everything with one call, page addresses and the Back button, the policy pages from the footer and while signed in, signing out, the onboarding steps and what each one sends, a step that cannot be saved, dashboard changes with one call each, loading new jobs on request and on coming back, a refresh that fails, taking back a refused change, deleting the account, the theme, the Terms dialog, unsubscribing from an email link and a link that is not valid |
| `src/components/LegalPage.test.tsx` | The business details that are set, the refund rule, links between the policies |
| `src/api/dashboard.test.ts` | Turning the API's answers into what the screens use and back, jobs with missing parts, links that are not web pages, a session that has ended |
| `src/components/SignInCard.test.tsx` | The switched-off Google button and the message when no client id is set |
| `src/auth/google.test.ts` | Client id checks, loading Google's script once, trying again after a failure |
| `src/components/PersonalDetailsCard.test.tsx` | Required fields, phone length, LinkedIn validation, clearing errors, city search while offline |
| `src/components/JobPreferencesStep.test.tsx` | Required fields, when a city is needed, clearing cities for Remote, choosing two different roles, the two-city limit |
| `src/components/SkillsCompaniesStep.test.tsx` | Required fields, adding skills, the skill limit, exact years, resume checks, no resume while it is switched off |
| `src/components/ChoosePlanStep.test.tsx` | Choosing Free, paid plans cannot be chosen, the saved choice, going back |
| `src/components/AlertsStep.test.tsx` | What Free includes, what is coming soon, finishing |
| `src/components/AllSetStep.test.tsx` | Summary of the choices, opening the dashboard |
| `src/components/DashboardView.test.tsx` | Sample jobs and jobs from the API, an empty list, profile score, filters and search, saved and applied lists, the details dialog, opening the other tabs, no resume while it is switched off, theme and logout buttons |
| `src/components/DashboardResumeTab.test.tsx` | Adding and removing a resume, the wrong file type, tailoring coming soon |
| `src/components/DashboardAlertsTab.test.tsx` | Pausing and resuming, the emails that were sent, what Free includes |
| `src/components/DashboardPlanTab.test.tsx` | The current plan, paid plans cannot be bought, the same features as in onboarding |
| `src/components/DashboardProfileTab.test.tsx` | Summaries, editing with the onboarding checks, staying open when saving fails, cancelling, data download, confirming deletion |
| `src/components/AdminDashboardView.test.tsx` | Against an admin API in memory (which also keeps the confirmation flags, like the real API): disabling and removing admin need an emailed code, a wrong code, cancelling, one flag for each purpose, no second code within the window, a code that cannot be emailed; health counts, periods, attention links and run details, running a failed slot again and a refusal, empty and failed states; companies filtered, searched and paged by the API, adding with checks and a refused duplicate, the board check, the active switch, resetting failures, deleting after asking, focus; the plans with their user counts, and payments filtered to review on the server; roles with keywords, rebuilt matches, a refused duplicate and a followed role that cannot be deleted; users filtered on the server, opened from Health, details without a phone number, plan and admin changes, disabling after asking, a refused change, sending a failed email again; the activity log with names, changed fields, filters and pages; billing user counts; the job search APIs (keys shown only for an emailed code, copying and hiding them, saving, testing, removing, the monthly limit with its estimate and warning, Bright Data, what is searched), the board types of a company; Insights figures and charts from the API, another period, and a failed load |
| `src/lib/phone.test.ts` | Phone numbers typed with and without the country code |
| `src/lib/chart.test.ts` | Axis values, money and percentages |
| `src/lib/adminActivity.test.ts` | How the repair actions, a change of the profile limits or the job APIs and unknown actions read in the activity log |
| `src/data/locations.test.ts` | The city search lists a city once |
| `src/data/limits.test.ts` | The profile limits: defaults, following a dashboard answer, reset |
| `src/App.admin.test.tsx` | `/admin` opens for admins only, its tabs from the address, the Admin button, signed-out and ordinary users sent elsewhere, every tab and no sample user in a production build |
| `src/lib/navigation.test.ts` | Which page each address opens, and browser history |
| `src/components/CompanyLogo.test.tsx`, `src/lib/companyLogo.test.ts` | Initials without a logo, the logo address with and without Brandfetch, the name search (once per company, another company's logo refused, a failed search), well-known names and Workday tenants |
| `src/main.test.tsx` | The app mounts into the real `index.html`; page title and language |

## Hosted payment links

`VITE_PAYMENT_LINK_PRO` and `VITE_PAYMENT_LINK_PREMIUM` (`lib/paymentLinks.ts`, built into the page; `PAYMENT_LINK_*` variables in the AWS deploy). A plan with a link counts as buyable, and its Upgrade button on the Plan tab opens a dialog ("Use the same email to pay", with the user's sign-in email and an OK button), and OK goes to that page (monthly only; it replaces our own payment page for that plan). A paid plan chosen in onboarding opens the same dialog after the last step. The plan switches on through the webhook, matched by the payer's email, for 30 days with no renewal; a payment from another email waits under Admin > Plans & billing > payments (status review) for an admin to set the plan on the Users page. See "Payments from a payment page or link" in [backend-architecture.md](backend-architecture.md#billing).
