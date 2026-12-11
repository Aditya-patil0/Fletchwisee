# Frontend

The React app in `frontend/`: what is built, how it is organised, and what is still mocked. System flows are in [flows.md](flows.md).

## Stack

| Part | Choice |
|---|---|
| Framework | React 19 + TypeScript, built with Vite |
| Styling | Tailwind CSS 4, through `@tailwindcss/vite`. There is no `tailwind.config` file; the theme is in `src/index.css` |
| Animation | `motion` |
| Icons | `lucide-react`, plus our own icons in `src/components/Icons.tsx` |
| Font | Plus Jakarta Sans, loaded from Google Fonts in `index.html` |
| Tests | Vitest + Testing Library, in jsdom |

## Screens

| Screen | Component | Status |
|---|---|---|
| Sign-in | `SignInCard` | Built, connected to the API. Google, or email or username with a password |
| Choose a password | `SetPasswordCard`, `FirstPasswordCard` | Built, connected to the API |
| Onboarding 1: personal details | `PersonalDetailsCard`, `OnboardingSidebar` | Built, connected to the API |
| Onboarding 2: job preferences | `JobPreferencesStep` | Built, connected to the API |
| Onboarding 3: skills and companies | `SkillsCompaniesStep` | Built, connected to the API. The resume is [switched off](#switching-features-on) |
| Onboarding 4: choose plan | `ChoosePlanStep` | Built. Only Free can be chosen, so there is nothing to save |
| Onboarding 5: alerts | `AlertsStep` | Built, connected to the API. Free plan options only |
| Onboarding 6: all set | `AllSetStep`, `CelebrationCanvas` | Built |
| Dashboard: home, jobs, saved | `DashboardView`, `DashboardSidebar`, `JobCard`, `JobFilterBar`, `JobDetailsModal` | Built, connected to the API. Shows the jobs the fetch worker stored |
| Dashboard: alerts, plan | `DashboardAlertsTab`, `DashboardPlanTab` | Built, connected to the API. Paid plans are "Coming soon" |
| Dashboard: resume | `DashboardResumeTab` | [Switched off](#switching-features-on). Not connected: the API cannot store a resume yet |
| Dashboard: profile | `DashboardProfileTab`, `EditDetailsDialog` | Built, connected to the API |
| Admin: health, catalog, users | `AdminDashboardView`, `AdminHealthTab`, `AdminCatalogTab`, `AdminUsersTab` | Built, on sample data. Local development only. Changes are lost on leaving |
| Admin: insights, plans and billing, activity log | `AdminInsightsTab`, `AdminBillingTab`, `AdminActivityTab` | Built, on sample data. Local development only. Billing is "Coming soon" |

### Page addresses

| Address | Page |
|---|---|
| `/onboarding/personal`, `preferences`, `skills`, `plan`, `alerts`, `done` | The six onboarding steps |
| `/set-password#token=...` | Choose a password, from the emailed link. Opens for everyone |
| `/dashboard` | Dashboard home |
| `/dashboard/jobs`, `saved`, `resume`, `alerts`, `plan`, `profile` | The other dashboard tabs. `resume` opens Home while it is switched off |
| `/admin`, `/admin/catalog`, `users`, `insights`, `billing`, `activity` | Admin tabs, in local development only |

- **Where it lives.** `lib/navigation.ts`, without a router library. Use `navigate(path)` to open a page and `usePath()` to read the address. nginx and Vite return `index.html` for every address.
- **Signed out.** Every address shows the sign-in screen, then opens that page after sign-in. Logout returns to `/`.
- **Not allowed yet.** A step opens once the one before it is complete, and the dashboard once all are. Other addresses lead to the step to continue with, or to the dashboard (`allowedPath`).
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
    api/auth.ts              API calls: sign in, sign out, passwords
    api/dashboard.ts         API calls: dashboard, answers, alerts, saved jobs, deleting the account
    auth/google.ts           loads Google's script and draws its button
    lib/onboarding.ts        which step is done, and the sample user's answers (localStorage)
    lib/photo.ts             makes a chosen photo small
    lib/timeAgo.ts           "2h ago"
    lib/theme.ts             light or dark choice (localStorage), shared dashboard styles
    lib/features.ts          features that can be switched on or off
    lib/resume.ts            resume file checks
    lib/password.ts          password rules and strength, username check
    lib/jobFilters.ts        job search and filters
    lib/profileCompleteness.ts  profile score
    lib/download.ts          downloads data as a JSON or CSV file
    lib/navigation.ts        page addresses, and which page a user may open
    lib/chart.ts             chart colours, axis values, money and percentages
    lib/pagination.ts        page count and range for lists
    data/adminData.ts        SAMPLE companies, roles, users and fetch runs for admin, and the plans
    data/adminInsights.ts    SAMPLE history for the admin charts
    data/dashboardJobs.ts    what a job card shows, and SAMPLE jobs for the sample user
    data/alertOptions.ts     alert channels and times, and what Free includes
    data/plans.ts            the three plans: prices and features
    data/roles.ts            SAMPLE roles for the sample user
    data/skillsAndCompanies.ts  skills, experience, company and qualification lists
    data/locations.ts        dial codes, Indian states, built-in cities, city search
    test/apiDashboard.ts     answers of the API for tests
    components/
      SignInCard.tsx         sign-in with Google or a password, asking for a link
      SetPasswordCard.tsx    page behind the emailed link, and the offer after Google sign-in
      NewPasswordForm.tsx    form for choosing a password
      PasswordField.tsx      password box with show/hide and the strength bar
      TextField.tsx          labelled text box for white cards
      AuthCard.tsx           white card of the signed-out pages
      OnboardingSidebar.tsx  onboarding progress
      PersonalDetailsCard.tsx  onboarding step 1
      JobPreferencesStep.tsx   onboarding step 2
      SkillsCompaniesStep.tsx  onboarding step 3
      ChoosePlanStep.tsx     onboarding step 4
      AlertsStep.tsx         onboarding step 5
      AllSetStep.tsx         onboarding step 6
      CelebrationCanvas.tsx  confetti behind step 6
      DashboardView.tsx      dashboard page and its tabs
      DashboardSidebar.tsx   dashboard navigation, plan, theme switch, logout
      DashboardResumeTab.tsx  add, replace or remove the resume
      DashboardAlertsTab.tsx  pause alerts, see what the plan includes
      DashboardPlanTab.tsx   current plan and paid plans
      DashboardProfileTab.tsx  saved answers, data download, account deletion
      EditDetailsDialog.tsx  opens an onboarding form to edit saved answers
      AdminDashboardView.tsx  admin page: navigation, sample data, changes
      AdminHealthTab.tsx     counts, issues, fetch runs, recent activity
      AdminCatalogTab.tsx    switches between companies and roles
      AdminCompanies.tsx     company list and form
      AdminRoles.tsx         role list and keyword form
      AdminUsersTab.tsx      user list and details
      AdminInsightsTab.tsx   revenue and performance trends
      AdminCharts.tsx        column chart and bar list
      AdminBillingTab.tsx    plans and their limits
      AdminActivityTab.tsx   all admin changes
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
      LegalModal.tsx         Terms and Privacy dialog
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
| Completing an onboarding step, or saving a form in the profile tab | 1: `PUT /api/me/details` with only that part. The answer is the new dashboard |
| Saving a job, marking it as applied, pausing alerts | 1 each, with an empty answer |

- **Where it lives.** `App.tsx` holds the data and makes the calls; the screens get it as props. `api/dashboard.ts` is the only place that knows the form of the API's answers.
- **Forms** stay open until the API has saved them. If that fails, the user sees why and keeps the input.
- **Small changes** show at once. They are sent one after the other, and taken back if the API refuses them.
- **In development** the browser shows `GET /api/dashboard` twice, because React's strict mode runs effects twice. A production build sends it once.

## Sign-in

A user signs in with Google, or with an email or username and a password. One account can have both.

**With Google.** The first sign-in also creates the account.

1. On load, `App` asks `GET /api/dashboard`, which also tells whether there is still a session. If so, the sign-in screen is skipped.
2. Otherwise `SignInCard` shows Google's button. Google returns an ID token.
3. The token goes to `POST /api/auth/google`. The API sets the session cookie, which scripts cannot read, so the frontend stores no token.
4. "Log out" and "Switch account" call `POST /api/auth/logout`. If that fails, the user stays on the page and sees a message, because the session is still open.

**With a password.** "Create an account" and "Forgot password?" both ask for the email address, and the API emails a link to `/set-password`. There the user chooses the password, and for a new account also the name and username.

- **First time with Google.** A user without a password is offered one after signing in. "Not now" is remembered in this browser. Later, the dashboard's profile tab emails a link to set one. A user who has a password changes it there with the current one.
- **The link's token** is removed from the address as soon as the page has read it. After a reload the user opens the link from the email again.
- **Strength bar.** Five parts, one for each rule: 8 characters, lower case, upper case, a number, a symbol. Only "Strong", with all five, is accepted. The rules are in `lib/password.ts` and must match `PasswordRules.cs` in the API.
- **Trying it locally.** Without email settings the API writes the link to its log.
- **Client id.** `VITE_GOOGLE_CLIENT_ID`, the same id as the API's `Google__ClientId`. It is public. Vite builds it into the page, so a new id needs a new build. Docker takes it from the root `.env`; for `npm run dev`, copy `frontend/.env.example` to `frontend/.env.local`. Without it the screen says that sign-in is not set up. How to get one: [backend-architecture.md](backend-architecture.md#sign-in).
- **The button is Google's.** Google does not give an ID token to a custom button, so its look can only be changed a little.
- **Sample user.** "Continue as sample user" opens the app without Google or the API, with made-up jobs. It exists only in local development. The answers are kept in this browser, under `fletchwise_sample_v1`.
- **API errors.** The messages for 400, 401, 403, 404, 409, 429 and 503 come from the API. Anything else shows a general message.

## Switching features on

| Setting | Default | Shows |
|---|---|---|
| `VITE_RESUME_ENABLED` | `false` | Resume upload in onboarding step 3, the Resume tab and profile card, the resume part of the profile score, and "Resume fit insights" in the Premium plan |

- **To switch it on,** set it to `true`. In Docker: in the root `.env`, then `docker compose up --build`. For `npm run dev`: in `frontend/.env.local`, then restart.
- **Build time.** Vite builds the value into the page, so every user gets the same setting, and a change needs a new build.
- **In code,** ask `isResumeEnabled()` in `lib/features.ts`. Add new switches there. Tests run with it off; a test that needs it calls `vi.stubEnv('VITE_RESUME_ENABLED', 'true')`.
- **Not ready to switch on.** The API cannot store a resume yet, so its details are lost on reload.
- **Profile scores change with it.** Without the resume's 15 points the rest is scaled up, so the same profile can show 71% with resumes off and 60% with them on. Mention this in the release notes when switching it.

## Switching features on

| Setting | Default | Shows |
|---|---|---|
| `VITE_RESUME_ENABLED` | `false` | Resume upload in onboarding step 3, the Resume tab and profile card, the resume part of the profile score, and "Resume fit insights" in the Premium plan |

- **To switch it on,** set it to `true`. In Docker: in the root `.env`, then `docker compose up --build`. For `npm run dev`: in `frontend/.env.local`, then restart.
- **Build time.** Vite builds the value into the page, so every user gets the same setting, and a change needs a new build.
- **In code,** ask `isResumeEnabled()` in `lib/features.ts`. Add new switches there. Tests run with it off; a test that needs it calls `vi.stubEnv('VITE_RESUME_ENABLED', 'true')`.
- **Profile scores change with it.** Without the resume's 15 points the rest is scaled up, so the same profile can show 71% with resumes off and 60% with them on. Mention this in the release notes when switching it.
- **Saved details.** Switching it off hides a resume that was added before, but does not delete its details.

## Personal details step

| Field | Required | Validation |
|---|---|---|
| Full name | Yes | Not empty |
| Email | Read-only | From signing in. Google or the emailed link has verified it |
| Mobile number and country code | Yes | 7 to 15 digits |
| On WhatsApp | No | On by default |
| Current city | Yes | Not empty; free text is accepted |
| LinkedIn URL | No | Contains `linkedin.com`, or is a plain profile name |
| Photo | No | Any image the browser can open. It is cut to a square of 192 pixels before it is saved, because it is loaded with every dashboard |

**City search uses outside services.** From 2 characters on, the typed text is sent to Photon (`photon.komoot.io`), and to Open-Meteo (`geocoding-api.open-meteo.com`) when Photon finds few places. If both fail, the built-in list in `data/locations.ts` still works.

**Date of birth.** The plan asks for it, but this screen does not, and nothing uses it.

## Job preferences step

| Field | Required | Rules |
|---|---|---|
| Primary role | Yes | One role |
| Secondary role | No | Cannot be the same as the primary role |
| Work mode | Yes | One or more of Remote, Hybrid, Onsite |
| Preferred locations | With Hybrid or Onsite | 1 or 2 cities. Hidden, and cleared on Next, when only Remote is chosen |

A new user starts with Full Stack Engineer, Backend Engineer and Hybrid already selected, and the current city from step 1 as the first location. City search uses the same outside services as step 1.

**Roles come from the database.** The list is sent with the dashboard, and shows the active rows of the `roles` table. Jobs are matched on these.

## Skills and companies step

| Field | Required | Rules |
|---|---|---|
| Top skills | Yes | 3 to 6. Pick from the list or type your own |
| Experience | Yes | A range, or exact years up to 50 with one decimal place |
| Company types | Yes | At least 2 of Startup, GCC, Product-based, Service-based |
| Dream companies | No | Up to 8. Pick from the list or type your own |
| Highest qualification | Yes | One from the list |
| Resume, when switched on | No | PDF, DOC or DOCX, up to 5 MB, checked by file name and size only |

A new user starts with sample answers from the design already filled in for everything except the resume.

**The resume file is not kept.** It is checked, and its name and size show until the page is reloaded.

**Experience** is saved as chosen, for example `1–3 yrs`, and its lower end as a whole number of years. Dream companies, qualification and experience are not used for matching jobs yet.

## Choose plan step

| Plan | Price | Can be chosen |
|---|---|---|
| Free | ₹0 | Yes |
| Pro | ₹200 a month | No, marked "Coming soon" |
| Premium | ₹1,000 a month | No, marked "Coming soon" |

**There is no checkout.** Billing is out of scope for now, so the paid plans cannot be bought and no screen asks for payment details. The original design has a demo checkout that asks for card details without taking a payment; it was left out on purpose.

Prices, limits and features are in `data/plans.ts`, which this step and the dashboard's plan tab both use. They match the `plans` table today (see [schema.md](schema.md#1-plans)); change both together, or load them from the API. A feature with `needsResume` shows only while resumes are switched on.

**WhatsApp and SMS.** The Pro card lists them, but the backend sends email only. Build them, or change the text, before selling Pro.

## Alerts step

| | Free plan | Coming soon |
|---|---|---|
| Channel | Email | WhatsApp, SMS |
| Time | Morning, 7:30 AM | Afternoon 1:30 PM, Evening 6:30 PM |

Only the Free plan can be chosen, so there is nothing to change on this screen yet. Finishing it saves the morning slot and completes the onboarding. The times shown here must match `SlotTimes` in the API's `ProfileWriter`.

## All set step

Shows the chosen role, work mode, locations and plan, and the time of the first alert. Alerts are sent once the fetch and prepare workers exist.

## Dashboard

| Tab | Shows |
|---|---|
| Home | Greeting, filters, the first 6 matching jobs, profile completeness, and counts of matched, applied and saved jobs |
| Jobs | All matching jobs, with the same filters |
| Saved | Two lists: saved jobs and applied jobs |
| Resume, when switched on | The resume's name and size, with upload, replace and remove. The skills from onboarding. Tailoring is "Coming soon" |
| Alerts | A switch to pause alerts, the channel and time Free includes, and the last 5 emails that were sent |
| Plan | The three plans, with the current one marked. Paid plans are "Coming soon" |
| Profile | A card for each saved answer, "Download my data" and "Delete account" |

- **Jobs.** The newest 100 that match the preferences. If there are more, the count shows "100+". The API decides which jobs match; see [backend-architecture.md](backend-architecture.md#dashboard-and-profile).
- **Saved and applied jobs** stay in their lists when they no longer match, for example after a change of role.
- **Parts a job may not have.** Match score, salary, skills and experience are known for the sample jobs only, so cards and filters leave them out. A filter offers only values that at least one job has.
- **Sample jobs.** Only the sample user sees the 12 made-up jobs, with a "Sample jobs" label. A production build does not contain them.
- **Applying.** "View and apply" opens the company's page in a new tab. "Mark applied" only records it; nothing is sent to the company.
- **Search and filters.** They look through the loaded jobs, so nothing older than the newest 100. They combine, and stay in place between Home and Jobs. Searching from any other tab opens Jobs.
- **Profile completeness.** Worked out from the onboarding answers in `lib/profileCompleteness.ts`: 45 to start with, up to 100. The resume adds the most, 15. While it is switched off, the other answers are scaled up so that 100 can still be reached.
- **Resume.** Same file checks as onboarding, from `lib/resume.ts`. As there, the file itself is not kept.
- **Pausing alerts.** The switch changes `users.alerts_enabled`, which the fetch and prepare workers will check once they are built (see [flows.md](flows.md#changing-a-slot-time-or-pausing-alerts)).
- **Recent alerts.** From `email_deliveries`. Empty until the workers send the first email.
- **Saving.** Saved jobs and the alert switch are saved at once; there is no save button.
- **Editing answers.** The profile cards open the onboarding forms for steps 1 to 3 in a dialog, so the rules are the same in both places. The dialog closes only with Cancel or Save, so a stray click does not lose edits. The sign-in email cannot be changed.
- **Downloading data.** Makes `fletchwise-data.json` in the browser with the profile, answers, plan and alert setting. It never includes the resume file.
- **Deleting the account.** After a confirmation, the API deletes the user with everything that belongs to it, and the user is signed out. This cannot be undone.
- **Theme.** Light or dark, saved in localStorage under `fletchwise_theme_v1`. Sign-in and onboarding are always dark.

## Admin dashboard

Run `npm run dev` and open `http://localhost:5173/admin`. "User view" returns to the user's own pages.

**It is not part of the production build.** It shows sample data and does not check the admin role yet, so `App.tsx` loads it only when `import.meta.env.DEV` is true, and Vite leaves the files out otherwise. Before changing that, show it only when the dashboard's `user.role` is `admin`. Every admin endpoint must check the role too.

| Tab | Shows |
|---|---|
| Health | Users, plan split, emails for the chosen period, the last fetch run, what needs attention, recent fetch runs and admin changes |
| Catalog: companies | Search, filters, add, edit, and a switch to stop fetching a company |
| Catalog: roles | Search, add, and edit the title keywords |
| Users | Search, filters, and a panel with preferences and recent emails. An admin can change the plan, admin access, and disable the user |
| Insights: revenue | Recurring revenue, paid users, churn, revenue by plan, subscriptions, sign-up to paid, recent payments |
| Insights: performance | Emails sent, delivered and bounced, send delay, new and matched jobs, fetch runs, top roles and companies |
| Plans & billing | The three plans, their limits and number of users. Read-only |
| Activity log | Every admin change, with a filter and a JSON export |

- **Sample data.** Everything comes from `data/adminData.ts`. The people and companies are made up; the role names and keywords are the seeded ones. Changes stay in memory.
- **Counts.** The Health figures are worked out from the same lists the other tabs show, so a change there shows up on Health.
- **Needs attention.** An active company is flagged at 5 failed fetches in a row, as in [workers.md](workers.md#w1-fetch-worker).
- **Company rules.** The name and the board slug must be unique, as in `companies`. The slug is saved in lower case. The website is optional.
- **Role rules.** The name must be unique, with at least one keyword. Keywords are saved in lower case, without repeats.
- **Alert times.** A lower plan uses only the first times the user chose, up to `plans.max_slots_per_day`.
- **Recent activity.** Every change adds a line, as the API must do in `audit_log`. Health shows the last five, the activity log shows all.
- **Insights has its own sample.** `data/adminInsights.ts` describes a bigger user base than the other tabs, and the page says so. Only the top roles and companies come from the Catalog tab. All totals and percentages are worked out from the sample.
- **Charts.** Plain HTML, no chart library. Each has a "Table" button with every value. Colours come from `SERIES_COLORS` in `lib/chart.ts`; blue and violet must not sit next to each other, because people with red-green colour blindness cannot tell them apart.
- **Exports.** The files are made in the browser and have "sample" in their names.

**For the API.**

- **Revenue** can come from `subscriptions`, `payments` and `plans`, once billing exists. Use the price paid, not today's plan price.
- **Performance** can come from `email_deliveries`, `jobs`, `job_roles` and `fetch_runs`. Bounces need the webhook.
- **Not recorded anywhere,** so left out: who viewed the plans, daily active users, and users without any matching job.
- **No retry or resend actions.** The design has buttons to retry companies, emails and fetch runs, to resend an alert, and to check a board slug. They only pretended to work, so they were left out. Each needs an endpoint.
- **Company types.** The form offers three. `company_types` now also has GCC; add it with the API.
- **Phone numbers are not shown.** They are stored encrypted, and the API can read them. Decide whether admins need them.
- **Role keywords.** Saving them must rebuild `job_roles` (see [flows.md](flows.md#admin-companies-and-roles)).

## Mocked parts: replace before any deployment

The signed-out pages, onboarding and the user dashboard use the API. What is left:

| Mock | What it does now | Replace with |
|---|---|---|
| Admin dashboard | Made-up data, and no check of the admin role. Local development only | Admin API, with the admin role it already checks |
| Resume upload, switched off | Shows the file's name until the page is reloaded | Upload to the API, which must check the file type itself |

## Tests

Run `npm test` in `frontend/`. CI runs lint, tests and the build on every pull request.

| File | Covers |
|---|---|
| `src/App.test.tsx` | Signing in with Google or a password, the emailed link, the password offer, sign-in errors, opening everything with one call, page addresses and the Back button, signing out, the sample user, the onboarding steps and what each one sends, a step that cannot be saved, dashboard changes with one call each, taking back a refused change, deleting the account, the theme, the Terms dialog |
| `src/api/dashboard.test.ts` | Turning the API's answers into what the screens use and back, jobs with missing parts, links that are not web pages, a session that has ended |
| `src/components/NewPasswordForm.test.tsx` | The strength bar, show and hide, username and password checks, errors from the API |
| `src/auth/google.test.ts` | Client id checks, loading Google's script once, trying again after a failure |
| `src/components/PersonalDetailsCard.test.tsx` | Required fields, LinkedIn validation, clearing errors, city search while offline |
| `src/components/JobPreferencesStep.test.tsx` | Required fields, when a city is needed, clearing cities for Remote, choosing two different roles, the two-city limit |
| `src/components/SkillsCompaniesStep.test.tsx` | Required fields, adding skills, the skill limit, exact years, resume checks, no resume while it is switched off |
| `src/components/ChoosePlanStep.test.tsx` | Choosing Free, paid plans cannot be chosen, the saved choice, going back |
| `src/components/AlertsStep.test.tsx` | What Free includes, what is coming soon, finishing |
| `src/components/AllSetStep.test.tsx` | Summary of the choices, opening the dashboard |
| `src/components/DashboardView.test.tsx` | Sample jobs and jobs from the API, an empty list, profile score, filters and search, saved and applied lists, the details dialog, opening the other tabs, no resume while it is switched off, theme and logout buttons |
| `src/components/DashboardResumeTab.test.tsx` | Adding and removing a resume, the wrong file type, tailoring coming soon |
| `src/components/DashboardAlertsTab.test.tsx` | Pausing and resuming, the emails that were sent, what Free includes |
| `src/components/DashboardPlanTab.test.tsx` | The current plan, paid plans cannot be bought, the same features as in onboarding |
| `src/components/DashboardProfileTab.test.tsx` | Summaries, editing with the onboarding checks, staying open when saving fails, cancelling, changing the password, asking for the link to set a first one, data download, confirming deletion |
| `src/components/AdminDashboardView.test.tsx` | Health counts, opening issues, company search, paging and form checks, role keywords, user filters and changes, focus |
| `src/components/AdminInsightsTab.test.tsx` | Revenue and performance figures, chart readout and table, exports, plans, the activity log |
| `src/data/adminInsights.test.ts`, `src/lib/chart.test.ts` | The sample history adds up; axis values, money and percentages |
| `src/App.admin.test.tsx` | `/admin` and its tabs open in development, and do nothing in a production build |
| `src/lib/navigation.test.ts` | Which page each address opens, and browser history |
| `src/main.test.tsx` | The app mounts into the real `index.html`; page title and language |
