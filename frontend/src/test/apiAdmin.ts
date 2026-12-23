import { vi } from 'vitest';
import type {
  ActivityChange,
  AdminUser,
  AdminUserDetails,
  Company,
  FetchRun,
  Health,
  Insights,
  JobApi,
  JobApiTest,
  ReadableKey,
  JobSearchAnswer,
  JobSearchValues,
  Payment,
  Role,
  SavedKey,
} from '../api/admin';

/** Answers of the admin API for tests. See `JobAlert.Api/Admin/`. */

export const COMPANY_TYPES = [
  { id: 1, code: 'service', name: 'Service-based' },
  { id: 2, code: 'product', name: 'Product-based' },
  { id: 3, code: 'startup', name: 'Startup' },
  { id: 4, code: 'gcc', name: 'GCC' },
  { id: 5, code: 'other', name: 'Other' },
];

const HOUR = 3_600_000;
const ago = (hours: number) => new Date(Date.now() - hours * HOUR).toISOString();

export function apiCompany(changes: Partial<Company> = {}): Company {
  return {
    id: 1,
    name: 'Acme Cloud',
    companyTypeId: 2,
    companyType: 'Product-based',
    isFromApi: false,
    atsType: 'greenhouse',
    slug: 'acmecloud',
    host: null,
    site: null,
    website: null,
    isActive: true,
    openJobs: 12,
    lastFetchedAt: ago(2),
    lastFetchStatus: 'ok',
    lastError: null,
    consecutiveFailures: 0,
    isFailing: false,
    createdAt: ago(100),
    ...changes,
  };
}

export function apiJobApi(changes: Partial<JobApi> = {}): JobApi {
  return {
    code: 'adzuna',
    name: 'Adzuna',
    isEnabled: true,
    appId: { isSet: false, isReadable: true, ending: null },
    apiKey: { isSet: false, isReadable: true, ending: null },
    needsAppId: false,
    callsPerRun: 25,
    monthlyLimit: 2500,
    callsThisMonth: 0,
    defaultCallsPerRun: 25,
    defaultMonthlyLimit: 2500,
    searchCount: 16,
    openJobs: 0,
    lastRunAt: null,
    lastStatus: null,
    lastError: null,
    lastCalls: 0,
    lastJobs: 0,
    lastNewJobs: 0,
    consecutiveFailures: 0,
    ...changes,
  };
}

const apiBoard = (code: JobApi['code'], name: string, openJobs: number) =>
  apiJobApi({
    code,
    name,
    appId: null,
    apiKey: null,
    callsPerRun: 0,
    monthlyLimit: null,
    defaultCallsPerRun: 0,
    defaultMonthlyLimit: null,
    searchCount: 0,
    openJobs,
  });

export function apiJobSearch(): JobSearchAnswer {
  const values: JobSearchValues = {
    searchTerms: ['software developer', 'data analyst'],
    countries: ['in', 'us'],
    locations: ['India', 'Remote'],
    maxAgeDays: 3,
    resultsPerPage: 50,
    keepDays: 14,
  };
  return {
    settings: values,
    defaults: values,
    ranges: {
      searchTerms: { min: 1, max: 50 },
      locations: { min: 1, max: 20 },
      maxAgeDays: { min: 1, max: 30 },
      resultsPerPage: { min: 10, max: 50 },
      keepDays: { min: 3, max: 60 },
      callsPerRun: { min: 1, max: 100 },
      monthlyLimit: { min: 1, max: 1_000_000 },
      countries: ['de', 'gb', 'in', 'us'],
    },
    runsPerDay: 3,
    apis: [
      apiJobApi({ needsAppId: true, callsThisMonth: 1240 }),
      apiJobApi({
        code: 'google_jobs',
        name: 'Google Jobs',
        appId: null,
        apiKey: { isSet: true, isReadable: true, ending: 'ab12' },
        callsPerRun: 2,
        monthlyLimit: 250,
        defaultCallsPerRun: 2,
        defaultMonthlyLimit: 250,
        searchCount: 4,
        openJobs: 31,
        lastRunAt: ago(2),
        lastStatus: 'failed',
        lastError: 'Google Jobs (SerpApi) answered 401 (check the key)',
        lastCalls: 1,
        consecutiveFailures: 2,
      }),
      apiJobApi({ code: 'jsearch', name: 'JSearch', appId: null, callsPerRun: 1, monthlyLimit: 100, defaultCallsPerRun: 1, defaultMonthlyLimit: 100, searchCount: 4 }),
      apiBoard('greenhouse', 'Greenhouse', 900),
      apiJobApi({ code: 'bright_data', name: 'Bright Data', callsPerRun: 55, monthlyLimit: 5000, defaultCallsPerRun: 55, defaultMonthlyLimit: 5000, searchCount: 4 }),
      apiBoard('lever', 'Lever', 12),
      apiBoard('ashby', 'Ashby', 0),
      apiBoard('smartrecruiters', 'SmartRecruiters', 0),
      apiBoard('workday', 'Workday', 1),
    ],
  };
}

export function apiRole(changes: Partial<Role> = {}): Role {
  return {
    id: 1,
    name: 'Backend Engineer',
    slug: 'backend-engineer',
    titleKeywords: ['backend', 'back end'],
    isActive: true,
    sortOrder: 10,
    followers: 3,
    matchedLast24h: 7,
    createdAt: ago(500),
    updatedAt: ago(500),
    ...changes,
  };
}

export function apiRun(changes: Partial<FetchRun> = {}): FetchRun {
  return {
    id: 1,
    slot: 'morning',
    startedAt: ago(1),
    finishedAt: ago(0.9),
    status: 'success',
    companiesTotal: 3,
    companiesFailed: 0,
    jobsSeen: 120,
    jobsNew: 9,
    errorSummary: null,
    ...changes,
  };
}

export function apiHealth(changes: Partial<Health> = {}): Health {
  const runs = [
    apiRun({
      id: 2,
      status: 'partial',
      companiesFailed: 1,
      errorSummary: 'Nexus: Greenhouse returned 404',
    }),
    apiRun({ id: 1, startedAt: ago(30), slot: 'evening' }),
  ];
  return {
    generatedAt: ago(0),
    days: 1,
    workersEnabled: true,
    emailConfigured: true,
    users: { total: 9, active: 6, onboarding: 2, unsubscribed: 1, disabled: 0, admins: 1 },
    usersByPlan: { free: 7, pro: 2, premium: 0 },
    companies: { total: 3, active: 2, inactive: 1, failing: 1 },
    lastRun: runs[0],
    recentRuns: runs,
    schedule: { idle: 6 },
    emails: {
      byStatus: { sent: 5, failed: 1, ready: 2 },
      sentLast24h: 5,
      dailyLimit: 300,
      oldestReadyMinutes: 3,
    },
    attention: [
      {
        kind: 'company-failing',
        severity: 'error',
        message: 'Nexus failed 6 fetches in a row: Greenhouse returned 404',
        entityType: 'company',
        entityId: '3',
      },
    ],
    recentAlerts: [{ subject: 'The morning fetch did not run', at: ago(2) }],
    recentActivity: [
      {
        id: 1,
        at: ago(3),
        actorUserId: 'a1',
        actor: 'Asha Rao',
        action: 'company.create',
        entityType: 'company',
        entityId: '1',
        entityName: 'Acme Cloud',
      },
    ],
    ...changes,
  };
}

export function apiUser(changes: Partial<AdminUser> = {}): AdminUser {
  return {
    id: 'u1',
    fullName: 'Priya Sharma',
    email: 'priya@example.com',
    plan: 'pro',
    isAdmin: false,
    status: 'active',
    alertsEnabled: true,
    usesGoogle: true,
    primaryRole: 'Backend Engineer',
    failedEmails: 0,
    createdAt: ago(48),
    lastLoginAt: ago(2),
    ...changes,
  };
}

export function apiUserDetails(user: AdminUser): AdminUserDetails {
  return {
    user,
    city: 'Pune',
    timezone: 'Asia/Kolkata',
    roles: [user.primaryRole ?? 'Backend Engineer', 'Full Stack Engineer'],
    companyTypes: ['Product-based', 'GCC'],
    workModes: ['hybrid'],
    locations: ['Pune, Maharashtra'],
    skills: ['Go', 'PostgreSQL'],
    experience: '1–3 yrs',
    slots: [
      { slot: 'morning', localTime: '07:30:00', isEnabled: true, status: 'idle' },
      { slot: 'evening', localTime: '18:30:00', isEnabled: user.plan !== 'free', status: 'idle' },
    ],
    recentEmails: [
      {
        id: 2,
        slot: 'morning',
        localDate: '2026-12-12',
        status: 'failed',
        jobCount: 6,
        totalMatches: 6,
        queuedAt: ago(5),
        sentAt: null,
        error: 'Mailbox unavailable',
      },
      {
        id: 1,
        slot: 'evening',
        localDate: '2026-12-11',
        status: 'sent',
        jobCount: 9,
        totalMatches: 9,
        queuedAt: ago(20),
        sentAt: ago(20),
      },
    ].map((email) => ({ error: null, ...email })) as AdminUserDetails['recentEmails'],
    savedJobs: 3,
  };
}

export function apiPayment(payment: Partial<Payment> = {}): Payment {
  return {
    id: 'p1',
    at: '2026-12-13T05:00:00Z',
    userId: 'u1',
    user: 'Priya Sharma',
    email: 'priya@example.com',
    amountPaise: 39900,
    currency: 'INR',
    status: 'captured',
    plan: 'pro',
    providerPaymentId: 'pay_1',
    providerSubscriptionId: 'sub_1',
    ...payment,
  };
}

export function apiActivity(changes: Partial<ActivityChange> = {}): ActivityChange {
  return {
    id: 1,
    at: ago(1),
    actorUserId: 'a1',
    actor: 'Asha Rao',
    action: 'company.update',
    entityType: 'company',
    entityId: '1',
    entityName: 'Acme Cloud',
    before: { name: 'Acme', atsSlug: 'acme', isActive: true },
    after: { name: 'Acme Cloud', atsSlug: 'acme', isActive: true },
    ...changes,
  };
}

const problem = (status: number, title: string, code?: string) =>
  Response.json({ title, ...(code ? { code } : {}) }, { status });

/**
 * An admin API in memory, as `fetch`. It keeps what it is sent, so a test can add a company and then
 * find it in the list. `calls` lists "METHOD url" in order.
 */
export function fakeAdminApi({
  companies = [
    apiCompany(),
    apiCompany({
      id: 2,
      name: 'Beta Labs',
      slug: 'betalabs',
      companyTypeId: 3,
      companyType: 'Startup',
      isActive: false,
    }),
    apiCompany({
      id: 3,
      name: 'Nexus',
      slug: 'nexus',
      consecutiveFailures: 6,
      isFailing: true,
      lastFetchStatus: 'failed',
      lastError: 'Greenhouse returned 404',
    }),
  ],
  roles = [
    apiRole(),
    apiRole({
      id: 2,
      name: 'QA Engineer',
      slug: 'qa-engineer',
      titleKeywords: ['qa engineer'],
      followers: 0,
      matchedLast24h: 1,
    }),
  ],
  health = apiHealth(),
  users = [
    apiUser(),
    apiUser({
      id: 'u2',
      fullName: 'Meera Iyer',
      email: 'meera@example.com',
      plan: 'free',
      status: 'onboarding',
      primaryRole: null,
    }),
    apiUser({
      id: 'u3',
      fullName: 'Rohan Verma',
      email: 'rohan@example.com',
      isAdmin: true,
      failedEmails: 2,
    }),
  ],
  activity = [
    apiActivity({
      id: 3,
      action: 'user.plan',
      entityType: 'user',
      entityId: 'u1',
      entityName: 'Priya Sharma',
      before: { plan: 'free' },
      after: { plan: 'pro' },
    }),
    apiActivity({
      id: 2,
      action: 'role.update',
      entityType: 'role',
      entityId: '8',
      entityName: 'QA Engineer',
      before: { name: 'QA Engineer', titleKeywords: ['qa'] },
      after: {
        role: { name: 'QA Engineer', titleKeywords: ['qa', 'tester'] },
        backfill: { added: 2, removed: 0 },
      },
    }),
    apiActivity({ id: 1 }),
  ],
  payments = [
    apiPayment(),
    apiPayment({
      id: 'p2',
      userId: null,
      user: null,
      email: 'stranger@example.com',
      amountPaise: 79900,
      status: 'review',
      plan: null,
      providerPaymentId: 'pay_2',
    }),
  ],
  jobSearch = apiJobSearch(),
}: {
  companies?: Company[];
  roles?: Role[];
  health?: Health;
  users?: AdminUser[];
  activity?: ActivityChange[];
  payments?: Payment[];
  jobSearch?: JobSearchAnswer;
} = {}) {
  const state = {
    companies: [...companies],
    roles: [...roles],
    users: [...users],
    activity: [...activity],
    payments: [...payments],
    /** The profile limits. The same ranges as the API's. */
    limits: { skillsMin: 3, skillsMax: 6, locationsMax: 2, dreamCompaniesMax: 20 },
    calls: [] as string[],
    /** The confirmation codes: the right code, the purposes unlocked so far, and the ones a code was asked for. */
    otp: { code: '123456', unlocked: new Set<string>(), asked: [] as string[], sendRefusal: null as string | null },
    /** The column lists of the users downloads. */
    exports: [] as string[],
    /** When set, the API refuses to start a fetch with this reason. */
    fetchRefusal: null as string | null,
    /** When set, the API refuses to save the limits with this reason. */
    limitsRefusal: null as string | null,
    jobSearch,
    /** When set, the API refuses to save what to search for with this reason. */
    jobSearchRefusal: null as string | null,
    jobApiTest: { works: true, search: 'software developer in IN', jobs: 50, matching: 41, error: null, callsThisMonth: 1241 } as JobApiTest,
    keyCodeRefusal: null as string | null,
    jobApiKeys: [{ code: 'google_jobs', appId: null, apiKey: 'serp-key-0123456789-ab12' }] as ReadableKey[],
  };

  const handle = (method: string, url: URL, body: Record<string, unknown>): Response => {
    const path = url.pathname;
    const id = Number(path.split('/')[4]);
    if (path === '/api/admin/health')
      return Response.json({ ...health, days: Number(url.searchParams.get('days')) });
    if (path === '/api/admin/company-types') return Response.json(COMPANY_TYPES);

    if (path === '/api/otp/status')
      return Response.json({ verified: state.otp.unlocked.has(url.searchParams.get('purpose')!), validUntil: null });
    if (path === '/api/otp/send') {
      if (state.otp.sendRefusal) return problem(503, state.otp.sendRefusal);
      state.otp.asked.push(String(body.purpose));
      return Response.json({ challengeId: `c${state.otp.asked.length}`, email: 'r*****@example.com', expiresInSeconds: 600 });
    }
    if (path === '/api/otp/verify') {
      const purpose = state.otp.asked[Number(String(body.challengeId).slice(1)) - 1];
      const right = String(body.code).replace(/ /g, '') === state.otp.code;
      if (right) state.otp.unlocked.add(purpose);
      return Response.json({ verified: right, attemptsLeft: 4 });
    }

    if (path === '/api/admin/companies/check-slug') {
      const found = body.slug === 'stripe';
      return Response.json({ found, jobCount: found ? 728 : 0, error: found ? null : 'Not found' });
    }
    if (path === '/api/admin/companies' && method === 'GET') {
      const q = url.searchParams;
      const search = q.get('search')?.toLowerCase() ?? '';
      const rows = state.companies
        .filter((c) => `${c.name} ${c.slug}`.toLowerCase().includes(search))
        .filter((c) => !q.has('typeId') || c.companyTypeId === Number(q.get('typeId')))
        .filter((c) => !q.has('active') || String(c.isActive) === q.get('active'))
        .filter((c) => !q.has('fromApi') || String(c.isFromApi) === q.get('fromApi'))
        .filter((c) => !q.has('failing') || String(c.isFailing) === q.get('failing'))
        .sort((a, b) => a.name.localeCompare(b.name));
      const size = Number(q.get('pageSize'));
      const page = Number(q.get('page'));
      return Response.json({
        items: rows.slice((page - 1) * size, page * size),
        total: rows.length,
      });
    }
    if (
      path === '/api/admin/companies' ||
      (path.startsWith('/api/admin/companies/') && method === 'PUT')
    ) {
      const others = state.companies.filter((c) => c.id !== id);
      if (others.some((c) => c.name.toLowerCase() === String(body.name).toLowerCase()))
        return problem(409, 'A company with this name already exists.');
      const type = COMPANY_TYPES.find((t) => t.id === body.companyTypeId)!;
      const old = state.companies.find((c) => c.id === id);
      const saved = apiCompany({
        ...(old ?? {
          id: Math.max(0, ...state.companies.map((c) => c.id)) + 1,
          openJobs: 0,
          lastFetchedAt: null,
          lastFetchStatus: null,
        }),
        ...(body as Partial<Company>),
        companyType: type.name,
        isFromApi: body.atsType === 'api',
      });
      state.companies = old
        ? state.companies.map((c) => (c.id === id ? saved : c))
        : [...state.companies, saved];
      return Response.json(saved);
    }
    if (path.endsWith('/reset-failures')) {
      const saved = {
        ...state.companies.find((c) => c.id === id)!,
        consecutiveFailures: 0,
        isFailing: false,
      };
      state.companies = state.companies.map((c) => (c.id === id ? saved : c));
      return Response.json(saved);
    }
    if (path.startsWith('/api/admin/companies/') && method === 'DELETE') {
      if (url.searchParams.get('confirm') !== 'true')
        return problem(400, 'Repeat with confirm=true.');
      state.companies = state.companies.filter((c) => c.id !== id);
      return Response.json({ id, name: 'x', jobsDeleted: 1 });
    }

    if (path === '/api/admin/users' && method === 'GET') {
      const q = url.searchParams;
      const search = q.get('search')?.toLowerCase() ?? '';
      const rows = state.users
        .filter((u) => `${u.fullName} ${u.email}`.toLowerCase().includes(search))
        .filter((u) => !q.has('plan') || u.plan === q.get('plan'))
        .filter((u) => !q.has('status') || u.status === q.get('status'))
        .filter((u) => !q.has('admin') || String(u.isAdmin) === q.get('admin'))
        .filter((u) => !q.has('failedEmail') || u.failedEmails > 0);
      const size = Number(q.get('pageSize'));
      const page = Number(q.get('page'));
      return Response.json({
        items: rows.slice((page - 1) * size, page * size),
        total: rows.length,
      });
    }
    if (path === '/api/admin/users/export') {
      if (!state.otp.unlocked.has('users_export'))
        return problem(403, 'Confirm with the code we email you to do this.', 'otp_required');
      state.exports.push(url.searchParams.get('columns') ?? '');
      return new Response(new Blob(['xlsx']), {
        headers: { 'Content-Disposition': 'attachment; filename="fletchwisee-users-2026-12-22.xlsx"' },
      });
    }
    if (path.startsWith('/api/admin/users/')) {
      const uid = path.split('/')[4];
      const user = state.users.find((u) => u.id === uid);
      if (!user) return problem(404, 'That user does not exist.');
      if (method === 'PUT') {
        if (body.isAdmin === false && user.email === 'rohan@example.com')
          return problem(
            409,
            'rohan@example.com is in Admin__Emails. Remove the address there first.'
          );
        // Like the API: the risky changes need their flag, which a right code sets.
        const locked =
          (body.isAdmin === true && !user.isAdmin && !state.otp.unlocked.has('admin_grant')) ||
          (body.isAdmin === false && user.isAdmin && !state.otp.unlocked.has('admin_remove')) ||
          (body.isActive === false && user.status !== 'disabled' && !state.otp.unlocked.has('user_disable'));
        if (locked) return problem(403, 'Confirm with the code we email you to do this.', 'otp_required');
        const saved: AdminUser = {
          ...user,
          ...(body.plan ? { plan: body.plan as AdminUser['plan'] } : {}),
          ...(body.isAdmin !== undefined ? { isAdmin: Boolean(body.isAdmin) } : {}),
          ...(body.isActive !== undefined ? { status: body.isActive ? 'active' : 'disabled' } : {}),
        };
        state.users = state.users.map((u) => (u.id === uid ? saved : u));
        return Response.json(apiUserDetails(saved));
      }
      return Response.json(apiUserDetails(user));
    }
    if (path === '/api/admin/fetch-runs') {
      if (state.fetchRefusal) return problem(409, state.fetchRefusal);
      return Response.json({ message: `The ${String(body.slot)} fetch has started.` });
    }
    if (path.startsWith('/api/admin/emails/') && path.endsWith('/resend'))
      return Response.json({ message: 'The morning email will be prepared and sent within a few minutes.' });
    if (path === '/api/admin/insights')
      return Response.json(apiInsights(Number(url.searchParams.get('days'))));
    if (path === '/api/admin/limits') {
      const answer = () =>
        Response.json({
          limits: state.limits,
          defaults: { skillsMin: 3, skillsMax: 6, locationsMax: 2, dreamCompaniesMax: 20 },
          min: { skillsMin: 1, skillsMax: 1, locationsMax: 1, dreamCompaniesMax: 1 },
          max: { skillsMin: 10, skillsMax: 30, locationsMax: 10, dreamCompaniesMax: 100 },
        });
      if (method === 'GET') return answer();
      if (state.limitsRefusal) return problem(400, state.limitsRefusal);
      state.limits = body as typeof state.limits;
      return answer();
    }
    if (path === '/api/admin/job-search') {
      if (method === 'PUT') {
        if (state.jobSearchRefusal) return problem(400, state.jobSearchRefusal);
        state.jobSearch = { ...state.jobSearch, settings: body as unknown as JobSearchValues };
      }
      return Response.json(state.jobSearch);
    }
    if (path === '/api/admin/job-apis/keys/code')
      return state.keyCodeRefusal
        ? problem(503, state.keyCodeRefusal)
        : Response.json({ email: 'owner@example.com' });
    if (path === '/api/admin/job-apis/keys')
      return body.code === '123456'
        ? Response.json(state.jobApiKeys)
        : problem(400, 'That code is not right. Check the newest email.');
    if (path.startsWith('/api/admin/job-apis/')) {
      const code = path.split('/')[4];
      if (path.endsWith('/test')) return Response.json(state.jobApiTest);
      const key = (old: SavedKey | null, value: unknown): SavedKey | null =>
        typeof value !== 'string'
          ? old
          : { isSet: value !== '', isReadable: true, ending: value.length >= 16 ? value.slice(-4) : null };
      const apis = state.jobSearch.apis.map((api) =>
        api.code !== code
          ? api
          : {
              ...api,
              isEnabled: (body.isEnabled as boolean | undefined) ?? api.isEnabled,
              callsPerRun: (body.callsPerRun as number | undefined) ?? api.callsPerRun,
              monthlyLimit:
                body.monthlyLimit === undefined ? api.monthlyLimit : (body.monthlyLimit as number) || null,
              appId: key(api.appId, body.appId),
              apiKey: key(api.apiKey, body.apiKey),
            }
      );
      state.jobSearch = { ...state.jobSearch, apis };
      return Response.json(state.jobSearch);
    }
    if (path === '/api/admin/payments/split')
      return Response.json({
        gstCharged: false,
        feePaise: 400,
        yearlyPriceMonths: 10,
        rows: [
          { plan: 'Pro', period: 'monthly', pricePaise: 39900, taxablePaise: 33814, cgstPaise: 3043, sgstPaise: 3043, feePaise: 400, keepPaise: 33414 },
          { plan: 'Premium', period: 'yearly', pricePaise: 799000, taxablePaise: 677119, cgstPaise: 60941, sgstPaise: 60940, feePaise: 400, keepPaise: 676719 },
        ],
      });
    if (path === '/api/admin/payments') {
      const q = url.searchParams;
      const rows = state.payments.filter((p) => !q.has('status') || p.status === q.get('status'));
      const size = Number(q.get('pageSize'));
      const page = Number(q.get('page'));
      return Response.json({ items: rows.slice((page - 1) * size, page * size), total: rows.length });
    }
    if (path === '/api/admin/activity') {
      const q = url.searchParams;
      const rows = state.activity.filter(
        (a) => !q.has('entityType') || a.entityType === q.get('entityType')
      );
      const size = Number(q.get('pageSize'));
      const page = Number(q.get('page'));
      return Response.json({
        items: rows.slice((page - 1) * size, page * size),
        total: rows.length,
      });
    }

    if (path === '/api/admin/roles' && method === 'GET') return Response.json(state.roles);
    if (path.endsWith('/backfill')) {
      return Response.json({
        role: state.roles.find((r) => r.id === id),
        backfill: { added: 4, removed: 1, since: ago(48) },
      });
    }
    if (path.startsWith('/api/admin/roles') && (method === 'POST' || method === 'PUT')) {
      if (
        state.roles.some(
          (r) => r.id !== id && r.name.toLowerCase() === String(body.name).toLowerCase()
        )
      )
        return problem(409, 'A role with this name already exists.');
      const old = state.roles.find((r) => r.id === id);
      const saved = apiRole({
        ...(old ?? {
          id: Math.max(0, ...state.roles.map((r) => r.id)) + 1,
          followers: 0,
          matchedLast24h: 0,
        }),
        ...(body as Partial<Role>),
      });
      state.roles = old
        ? state.roles.map((r) => (r.id === id ? saved : r))
        : [...state.roles, saved];
      return Response.json({ role: saved, backfill: { added: 2, removed: 0, since: ago(48) } });
    }
    if (path.startsWith('/api/admin/roles/') && method === 'DELETE') {
      const role = state.roles.find((r) => r.id === id)!;
      if (role.followers > 0)
        return problem(409, `${role.followers} users follow this role. Deactivate it instead.`);
      state.roles = state.roles.filter((r) => r.id !== id);
      return Response.json({ id, name: role.name });
    }
    return problem(404, `No fake answer for ${method} ${path}`);
  };

  const fetch = vi.fn(async (input: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET';
    state.calls.push(`${method} ${input}`);
    const body = init?.body ? (JSON.parse(init.body as string) as Record<string, unknown>) : {};
    return handle(method, new URL(input, 'http://localhost'), body);
  });
  return { state, fetch };
}

/** An insights answer: `days` days ending 2026-12-10, with two emails a day and one run a day. */
export function apiInsights(days: number): Insights {
  const list = Array.from({ length: days }, (_, i) => {
    const date = new Date(Date.UTC(2026, 11, 10 - (days - 1 - i))).toISOString().slice(0, 10);
    return {
      date,
      sentMorning: 2,
      sentAfternoon: 0,
      sentEvening: 0,
      sentOnDemand: i === days - 1 ? 1 : 0,
      jobsNew: 5,
      jobsMatched: 3,
      revenuePaise: i === days - 1 ? 39900 : 0,
    };
  });
  return {
    period: days,
    from: list[0].date,
    to: list[list.length - 1].date,
    days: list,
    emails: { sent: 20, failed: 0, bounced: 1, complained: 0, averageSendDelaySeconds: 42 },
    runs: list.map((d, i) => ({
      date: d.date,
      slot: 'morning' as const,
      status: i === 0 ? ('failed' as const) : ('success' as const),
    })),
    topRoles: [{ name: 'Backend Engineer', count: 12 }],
    topCompanies: [{ name: 'Stripe', count: 728 }],
    signedUp: 3,
    onboarded: 2,
    revenue: { revenuePaise: 39900, payments: 1, toReview: 1, paidUsers: 4 },
  };
}
