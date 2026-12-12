import { vi } from 'vitest';
import type { Company, FetchRun, Health, Role } from '../api/admin';

/** Answers of the admin API for tests. See `JobAlert.Api/Admin/`. */

export const COMPANY_TYPES = [
  { id: 1, code: 'service', name: 'Service-based' },
  { id: 2, code: 'product', name: 'Product-based' },
  { id: 3, code: 'startup', name: 'Startup' },
  { id: 4, code: 'gcc', name: 'GCC' },
];

const HOUR = 3_600_000;
const ago = (hours: number) => new Date(Date.now() - hours * HOUR).toISOString();

export function apiCompany(changes: Partial<Company> = {}): Company {
  return {
    id: 1,
    name: 'Acme Cloud',
    companyTypeId: 2,
    companyType: 'Product-based',
    slug: 'acmecloud',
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
    recentActivity: [
      {
        id: 1,
        at: ago(3),
        actorUserId: 'a1',
        actor: 'Asha Rao',
        action: 'company.create',
        entityType: 'company',
        entityId: '1',
      },
    ],
    ...changes,
  };
}

const problem = (status: number, title: string) => Response.json({ title }, { status });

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
}: { companies?: Company[]; roles?: Role[]; health?: Health } = {}) {
  const state = { companies: [...companies], roles: [...roles], calls: [] as string[] };

  const handle = (method: string, url: URL, body: Record<string, unknown>): Response => {
    const path = url.pathname;
    const id = Number(path.split('/')[4]);
    if (path === '/api/admin/health')
      return Response.json({ ...health, days: Number(url.searchParams.get('days')) });
    if (path === '/api/admin/company-types') return Response.json(COMPANY_TYPES);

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
