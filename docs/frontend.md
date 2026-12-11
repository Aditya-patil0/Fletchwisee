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
| Sign-in, sign-up, password reset | `AuthFlowCard` | Built, mock auth |
| Onboarding 1: personal details | `PersonalDetailsCard`, `OnboardingSidebar` | Built, saved in the browser only |
| Onboarding 2: job preferences | `JobPreferencesStep` | Built, saved in the browser only |
| Onboarding 3: skills and companies | `SkillsCompaniesStep` | Built, saved in the browser only. The resume file is not kept |
| Onboarding 4: choose plan | `ChoosePlanStep` | Built, saved in the browser only. Only Free can be chosen |
| Onboarding 5: alerts | `AlertsStep` | Built, saved in the browser only. Free plan options only |
| Onboarding 6: all set | `AllSetStep`, `CelebrationCanvas` | Built |
| Dashboard: home, jobs, saved | `DashboardView`, `DashboardSidebar`, `JobCard`, `JobFilterBar`, `JobDetailsModal` | Built, on sample jobs. Saved and applied marks are lost on logout or reload |
| Dashboard: resume, alerts, plan | `DashboardResumeTab`, `DashboardAlertsTab`, `DashboardPlanTab` | Built, saved in the browser only. Resume tailoring and paid plans are "Coming soon" |
| Dashboard: profile | `DashboardProfileTab`, `EditDetailsDialog` | Built, saved in the browser only |
| Admin: health, catalog, users | `AdminDashboardView`, `AdminHealthTab`, `AdminCatalogTab`, `AdminUsersTab` | Built, on sample data. Local development only. Changes are lost on leaving |
| Admin: insights, plans and billing, activity log | `AdminInsightsTab`, `AdminBillingTab`, `AdminActivityTab` | Built, on sample data. Local development only. Billing is "Coming soon" |

There is no router yet. `App.tsx` switches between screens with its `stage` state: `auth`, `onboarding`, then `dashboard`. The admin dashboard opens over them at `#admin`. Every sign-in goes through onboarding, with saved answers filled in. Within onboarding, `onboardingStep` is the current step. The sidebar lists all six, and a step opens once the one before it is complete. Each step saves its answers when it is completed.

## Layout

```
frontend/
  index.html                 page title, meta tags, font, #root
  src/
    main.tsx                 mounts <App /> into #root
    App.tsx                  switches between sign-in, onboarding and the dashboard
    index.css                Tailwind import, theme, background animations
    lib/accounts.ts          MOCK account store (localStorage)
    lib/onboarding.ts        MOCK store for onboarding answers (localStorage)
    lib/theme.ts             light or dark choice (localStorage), shared dashboard styles
    lib/resume.ts            resume file checks
    lib/jobFilters.ts        job search and filters
    lib/profileCompleteness.ts  profile score
    lib/download.ts          downloads data as a JSON or CSV file
    lib/chart.ts             chart colours, axis values, money and percentages
    lib/pagination.ts        page count and range for lists
    data/adminData.ts        SAMPLE companies, roles, users and fetch runs for admin, and the plans
    data/adminInsights.ts    SAMPLE history for the admin charts
    data/dashboardJobs.ts    SAMPLE jobs
    data/alertOptions.ts     alert channels and times, and what Free includes
    data/roles.ts            role list (placeholder)
    data/skillsAndCompanies.ts  skills, experience, company and qualification lists
    data/locations.ts        dial codes, Indian states, built-in cities, city search
    components/
      AuthFlowCard.tsx       sign-in, sign-up and password reset
      OtpInput.tsx           6-digit code input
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

`src/api`, `src/auth` and `src/pages` are empty placeholders.

## Sign-in steps

`AuthFlowCard` holds the current step in its `view` state.

| View | Purpose | Validation |
|---|---|---|
| `welcome` | Enter an email, or continue with Google | Email is required and well formed |
| `password` | Enter the password | At least 6 characters; must match if the account already exists |
| `options` | Choose another way to sign in | none |
| `signup` | Create an account | Name is required, valid email, password of at least 8 characters, passwords match |
| `forgot` | Enter the email, then the 6-digit code and a new password | Code must match, new password of at least 8 characters |

On success it calls `onAuthenticated({ email, name, method })`.

## Personal details step

| Field | Required | Validation |
|---|---|---|
| Full name | Yes | Not empty |
| Email | Read-only | Comes from sign-in. The "verified" label is fixed text; nothing checks the address yet |
| Mobile number and country code | Yes | 7 to 15 digits |
| On WhatsApp | No | On by default |
| Current city | Yes | Not empty; free text is accepted |
| LinkedIn URL | No | Contains `linkedin.com`, or is a plain profile name |
| Photo | No | Any image. There is no size limit, so a large one can fail to save |

**City search uses outside services.** From 2 characters on, the typed text is sent to Photon (`photon.komoot.io`), and to Open-Meteo (`geocoding-api.open-meteo.com`) when Photon finds few places. If both fail, the built-in list in `data/locations.ts` still works.

**Differences from the planned profile.** The flow in [flows.md](flows.md#sign-in-and-onboarding) collects a date of birth, which this screen does not. This screen collects city, LinkedIn URL and photo, which that flow does not mention. Settle this before building the profile API.

## Job preferences step

| Field | Required | Rules |
|---|---|---|
| Primary role | Yes | One role |
| Secondary role | No | Cannot be the same as the primary role |
| Work mode | Yes | One or more of Remote, Hybrid, Onsite |
| Preferred locations | With Hybrid or Onsite | 1 or 2 cities. Hidden, and cleared on Next, when only Remote is chosen |

A new user starts with Full Stack Developer, Backend Developer and Hybrid already selected, and the current city from step 1 as the first location. City search uses the same outside services as step 1.

**Differences from the database.** Settle these before building the preferences API:

- **Roles do not match.** The screen offers 24 roles from `data/roles.ts`; the `roles` table is seeded with 8, under different names (for example "Backend Developer" here, "Backend Engineer" there). Jobs are matched on the table's roles, so the screen should load its list from the API.
- **Role count.** The screen allows 2 roles; the plan in [flows.md](flows.md#sign-in-and-onboarding) allows 1 to 5.
- **Work mode values.** The screen uses `Remote`, `Hybrid`, `Onsite`; `user_preferences.work_modes` stores them in lower case.

## Skills and companies step

| Field | Required | Rules |
|---|---|---|
| Top skills | Yes | 3 to 6. Pick from the list or type your own |
| Experience | Yes | A range, or exact years up to 50 with one decimal place |
| Company types | Yes | At least 2 of Startup, GCC, Product-based, Service-based |
| Dream companies | No | Up to 8. Pick from the list or type your own |
| Highest qualification | Yes | One from the list |
| Resume | No | PDF, DOC or DOCX, up to 5 MB, checked by file name and size only |

A new user starts with sample answers from the design already filled in for everything except the resume.

**The resume file is not kept.** Only its name, size, type and the time it was chosen are saved.

**Differences from the database.** Settle these before building the preferences API:

- **Company types.** `company_types` has service, product and startup, but no GCC. The screen asks for at least 2 and allows all 4; the plan in [flows.md](flows.md#sign-in-and-onboarding) allows 1 to 3.
- **Experience.** The screen saves text such as `1–3 yrs` or `4.5 yrs`; `user_preferences.experience_years` is one whole number.
- **No column yet** for dream companies, qualification or resume. Nothing in job matching uses them.

## Choose plan step

| Plan | Price | Can be chosen |
|---|---|---|
| Free | ₹0 | Yes |
| Pro | ₹200 a month | No, marked "Coming soon" |
| Premium | ₹1,000 a month | No, marked "Coming soon" |

**There is no checkout.** Billing is out of scope for now, so the paid plans cannot be bought and no screen asks for payment details. The original design has a demo checkout that asks for card details without taking a payment; it was left out on purpose.

Prices and limits are fixed text in `ChoosePlanStep` and again in `DashboardPlanTab`. They match the `plans` table today (see [schema.md](schema.md#1-plans)); change all three together, or load them from the API.

**WhatsApp and SMS.** The Pro card lists them, but the backend sends email only. Build them, or change the text, before selling Pro.

## Alerts step

| | Free plan | Coming soon |
|---|---|---|
| Channel | Email | WhatsApp, SMS |
| Time | Morning, 7:30 AM | Afternoon 1:30 PM, Evening 6:30 PM |

Only the Free plan can be chosen, so there is nothing to change on this screen yet. Finishing it saves `{ channels: ['email'], slots: ['morning'] }`.

**For the API.** The slots match `notification_schedule.slot_type`. The times are fixed here, while `local_time` lets each user pick their own. There is no column for the channel.

## All set step

Shows the chosen role, work mode, locations and plan, and the time of the first alert. No alert is really scheduled until onboarding is connected to the API.

## Dashboard

| Tab | Shows |
|---|---|
| Home | Greeting, filters, the first 6 matching jobs, profile completeness, and counts of matched, applied and saved jobs |
| Jobs | All matching jobs, with the same filters |
| Saved | Two lists: saved jobs and applied jobs |
| Resume | The resume's name and size, with upload, replace and remove. The skills from onboarding. Tailoring is "Coming soon" |
| Alerts | A switch to pause alerts, the channel and time Free includes, and an empty list of recent alerts |
| Plan | The three plans, with the current one marked. Paid plans are "Coming soon" |
| Profile | A card for each saved answer, "Download my data" and "Delete account" |

- **Sample jobs.** The 12 jobs in `data/dashboardJobs.ts` are made up, and so are their match scores. Every user sees the same ones, whatever their preferences. A "Sample jobs" label shows on the Home, Jobs and Saved tabs; remove it when the jobs come from the API.
- **Applying.** "Mark applied" only records that the user applied. Nothing is sent to the company, and the sample links are not opened. With real jobs, add a link to `jobs.url`.
- **Search and filters.** They combine, and stay in place between Home and Jobs. Searching from any other tab opens Jobs.
- **Profile completeness.** Worked out from the onboarding answers in `lib/profileCompleteness.ts`: 45 to start with, up to 100. The resume adds the most, 15.
- **Resume.** Same file checks as onboarding, from `lib/resume.ts`. As there, the file itself is not kept.
- **Pausing alerts.** The switch saves `alertsEnabled` in the browser. It matches `users.alerts_enabled`, which the fetch and prepare workers will check once they are built (see [flows.md](flows.md#changing-a-slot-time-or-pausing-alerts)).
- **Recent alerts.** Always empty for now. Fill it from `email_deliveries` once the API exists.
- **Saving.** Resume and alert changes are saved at once; there is no save button.
- **Editing answers.** The profile cards open the onboarding forms for steps 1 to 3 in a dialog, so the rules are the same in both places. The dialog closes only with Cancel or Save, so a stray click does not lose edits. The sign-in email cannot be changed.
- **Downloading data.** Makes `fletchwise-data.json` in the browser with the profile, answers, plan and alert setting. It never includes the password or the resume file.
- **Deleting the account.** Removes the mock account and its answers from this browser. The API must do the real deletion: the tables that cascade from `users` are listed in [schema.md](schema.md#foreign-key-delete-behaviour).
- **Theme.** Light or dark, saved in localStorage under `fletchwise_theme_v1`. Sign-in and onboarding are always dark.

**Differences from the database.** Settle these before building the jobs API:

- **No table** for saved or applied jobs.
- **No column** for match score, salary, skills or required experience on `jobs`.
- **Categories.** The FAANG, MANGO and GCC filters have no match in `company_types`.

## Admin dashboard

Run `npm run dev` and open `http://localhost:5173/#admin`. "User view" returns to the screen you were on.

**It is not part of the production build.** The frontend has no real login yet, so `App.tsx` loads it only when `import.meta.env.DEV` is true, and Vite leaves the files out otherwise. Before changing that, connect sign-in to the API and show it only when `GET /api/me` returns the role `admin`. Every admin endpoint must check the role too.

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
- **Company types.** The form offers the three in `company_types`. The design also has GCC; see [Skills and companies step](#skills-and-companies-step).
- **Phone numbers are not shown.** They are stored encrypted. Decide whether admins need them.
- **Role keywords.** Saving them must rebuild `job_roles` (see [flows.md](flows.md#admin-companies-and-roles)).

## Mocked parts: replace before any deployment

Nothing in the UI calls the API yet.

| Mock | What it does now | Replace with |
|---|---|---|
| Email and password | Any password is accepted for a new email. Accounts, **including plain-text passwords**, are saved in localStorage under `fletchwise_accounts_v1` | Remove it. The planned design is Google sign-in only, and `users` has no password column |
| Continue with Google | Never contacts Google. Uses the typed email, or a sample user | Google ID token sent to `POST /api/auth/google`, which is built and sets a session cookie (see [backend-architecture.md](backend-architecture.md#sign-in)) |
| Onboarding answers and dashboard changes | Saved in localStorage under `fletchwise_onboarding_v4`, keyed by email, **unencrypted** (includes the phone number) | Profile API, which encrypts the phone number |
| Dashboard jobs | 12 made-up jobs, the same for every user | Jobs API |
| Admin dashboard | Made-up data, and no login. Local development only | Admin API, with the admin role it already checks |
| Account deletion | Clears this browser only | API endpoint that deletes the user |
| Saved and applied jobs | Kept in memory until logout or reload | New table and API |
| Resume upload | Saves the file's details only, not the file | Upload to the API, which must check the file type itself |
| Password reset | Creates the code in the browser and shows it on screen | Remove it together with passwords |

Use throwaway passwords when testing.

## Tests

Run `npm test` in `frontend/`. CI runs lint, tests and the build on every pull request.

| File | Covers |
|---|---|
| `src/App.test.tsx` | Sign-in screen content, email and password validation, moving on to onboarding, moving between steps, reloading saved details, opening the dashboard, the theme, saving dashboard changes, deleting the account, switching account, the Terms dialog |
| `src/components/PersonalDetailsCard.test.tsx` | Required fields, LinkedIn validation, clearing errors, city search while offline |
| `src/components/JobPreferencesStep.test.tsx` | Required fields, when a city is needed, clearing cities for Remote, choosing two different roles, the two-city limit |
| `src/components/SkillsCompaniesStep.test.tsx` | Required fields, adding skills, the skill limit, exact years, resume checks |
| `src/components/ChoosePlanStep.test.tsx` | Choosing Free, paid plans cannot be chosen, the saved choice, going back |
| `src/components/AlertsStep.test.tsx` | What Free includes, what is coming soon, finishing |
| `src/components/AllSetStep.test.tsx` | Summary of the choices, opening the dashboard |
| `src/components/DashboardView.test.tsx` | Sample jobs, profile score, filters and search, saved and applied lists, the details dialog, opening the other tabs, theme and logout buttons |
| `src/components/DashboardResumeTab.test.tsx` | Adding and removing a resume, the wrong file type, tailoring coming soon |
| `src/components/DashboardAlertsTab.test.tsx` | Pausing and resuming, what Free includes |
| `src/components/DashboardPlanTab.test.tsx` | The current plan, paid plans cannot be bought |
| `src/components/DashboardProfileTab.test.tsx` | Summaries, editing with the onboarding checks, cancelling, data download, confirming deletion |
| `src/components/AdminDashboardView.test.tsx` | Health counts, opening issues, company search, paging and form checks, role keywords, user filters and changes, focus |
| `src/components/AdminInsightsTab.test.tsx` | Revenue and performance figures, chart readout and table, exports, plans, the activity log |
| `src/data/adminInsights.test.ts`, `src/lib/chart.test.ts` | The sample history adds up; axis values, money and percentages |
| `src/App.admin.test.tsx` | `#admin` opens in development and does nothing in a production build |
| `src/main.test.tsx` | The app mounts into the real `index.html`; page title and language |
