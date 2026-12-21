import React, { useEffect, useState } from 'react';
import { Loader2, Pencil, Plus } from 'lucide-react';
import {
  checkSlug,
  deleteCompany,
  getCompanies,
  getCompanyTypes,
  resetCompanyFailures,
  saveCompany,
  type BoardType,
  type Company,
  type CompanyBoard,
  type CompanyDraft,
  type CompanyQuery,
  type CompanyType,
  type Page,
} from '../api/admin';
import { errorMessage } from '../api/client';
import { getAdminStyles, type Theme } from '../lib/theme';
import { formatTimeAgo } from '../lib/timeAgo';
import { FilterChips, Pagination, SearchBox, SidePanel, Switch, TextField } from './AdminControls';
import { Dialog } from './Dialog';

/** 'All', 'From job APIs', 'Failing', 'Inactive', or the name of a company type. */
export type CompanyFilter = string;

interface AdminCompaniesProps {
  theme: Theme;
  initialFilter: CompanyFilter;
  onNotify: (message: string) => void;
}

const PAGE_SIZE = 10;
// Waits this long after the last key press before searching.
const SEARCH_DELAY_MS = 300;

const FROM_APIS = 'From job APIs';

const LOWER_SLUG = /^[a-z0-9][a-z0-9_-]{0,98}$/;
const ANY_SLUG = /^[A-Za-z0-9][A-Za-z0-9._-]{0,98}$/;
const WORKDAY_HOST = /^[a-z0-9-]{1,63}\.wd\d{1,4}\.myworkdayjobs\.com$/;

const BOARDS: Record<
  BoardType,
  { name: string; slugLabel: string; hint: string; pattern: RegExp; slugError: string }
> = {
  greenhouse: {
    name: 'Greenhouse',
    slugLabel: 'Greenhouse board slug',
    hint: 'The last part of boards.greenhouse.io/…',
    pattern: LOWER_SLUG,
    slugError: 'Enter the board slug: lower case letters, numbers, - and _ only.',
  },
  lever: {
    name: 'Lever',
    slugLabel: 'Lever board slug',
    hint: 'The part after jobs.lever.co/, with the same capital letters.',
    pattern: ANY_SLUG,
    slugError: 'Enter the board slug: letters, numbers, ., - and _ only.',
  },
  ashby: {
    name: 'Ashby',
    slugLabel: 'Ashby board slug',
    hint: 'The part after jobs.ashbyhq.com/',
    pattern: /^[A-Za-z0-9][A-Za-z0-9 ._&+-]{0,98}$/,
    slugError: 'Enter the board slug as it is in the address, without slashes.',
  },
  smartrecruiters: {
    name: 'SmartRecruiters',
    slugLabel: 'SmartRecruiters board slug',
    hint: 'The part after jobs.smartrecruiters.com/',
    pattern: ANY_SLUG,
    slugError: 'Enter the board slug: letters, numbers, ., - and _ only.',
  },
  workday: {
    name: 'Workday',
    slugLabel: 'Workday tenant',
    hint: 'Usually the first part of the host, for example “acme”.',
    pattern: LOWER_SLUG,
    slugError: 'Enter the tenant: letters, numbers, - and _ only.',
  },
};

const BOARD_TYPES = Object.keys(BOARDS) as BoardType[];

/** The query for the API. The filters are chips, so only one applies at a time. */
function toQuery(
  filter: CompanyFilter,
  types: CompanyType[],
  search: string,
  page: number
): CompanyQuery {
  const query: CompanyQuery = { search: search.trim(), page, pageSize: PAGE_SIZE };
  if (filter === 'Failing') query.failing = true;
  else if (filter === 'Inactive') query.active = false;
  else if (filter === FROM_APIS) query.fromApi = true;
  else query.typeId = types.find((type) => type.name === filter)?.id;
  return query;
}

/** The companies jobs are fetched from. Search, filters and pages are worked out by the API. */
export function AdminCompanies({ theme, initialFilter, onNotify }: AdminCompaniesProps) {
  const { panel, mutedText, divider, divide } = getAdminStyles(theme);
  const [types, setTypes] = useState<CompanyType[] | null>(null);
  const [search, setSearch] = useState('');
  const [query, setQuery] = useState({ search: '', filter: initialFilter, page: 1 });
  const [result, setResult] = useState<Page<Company> | null>(null);
  const [error, setError] = useState<string | null>(null);
  // Changing it loads the page again, for example after a company was added.
  const [version, setVersion] = useState(0);
  // The company in the form, 'new' for an empty form, or null when it is closed.
  const [editing, setEditing] = useState<Company | 'new' | null>(null);

  useEffect(() => {
    let ignore = false;
    getCompanyTypes().then(
      (loaded) => !ignore && setTypes(loaded),
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, []);

  useEffect(() => {
    const timer = setTimeout(
      () => setQuery((prev) => (prev.search === search ? prev : { ...prev, search, page: 1 })),
      SEARCH_DELAY_MS
    );
    return () => clearTimeout(timer);
  }, [search]);

  useEffect(() => {
    if (!types) return;
    let ignore = false;
    getCompanies(toQuery(query.filter, types, query.search, query.page)).then(
      (loaded) => {
        if (ignore) return;
        setResult(loaded);
        setError(null);
      },
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, [types, query, version]);

  /** Puts the saved company in place of the old one, so the page does not jump. */
  const replace = (company: Company) =>
    setResult(
      (prev) =>
        prev && { ...prev, items: prev.items.map((row) => (row.id === company.id ? company : row)) }
    );

  const handleToggle = async (company: Company, isActive: boolean) => {
    try {
      replace(await saveCompany(company.id, { ...toDraft(company), isActive }));
      onNotify(`${company.name} is ${isActive ? 'active' : 'inactive'}.`);
    } catch (reason) {
      onNotify(errorMessage(reason));
    }
  };

  const filters = ['All', ...(types ?? []).map((type) => type.name), FROM_APIS, 'Failing', 'Inactive'];
  const rows = result?.items ?? [];

  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <SearchBox theme={theme} label="Search companies" value={search} onChange={setSearch} />
        <FilterChips
          theme={theme}
          label="Filter companies"
          options={filters}
          value={query.filter}
          onChange={(filter) => setQuery((prev) => ({ ...prev, filter, page: 1 }))}
        />
        <button
          type="button"
          onClick={() => setEditing('new')}
          disabled={!types}
          className="inline-flex h-9 cursor-pointer items-center gap-1.5 rounded-[9px] bg-[#2563EB] px-4 text-[12.5px] font-semibold whitespace-nowrap text-white transition-colors hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-60 sm:ml-auto"
        >
          <Plus className="h-4 w-4" />
          Add company
        </button>
      </div>

      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#F87171]">
          {error}
        </p>
      )}

      <div className={`grid grid-cols-1 gap-4 ${editing ? 'xl:grid-cols-[1fr_320px]' : ''}`}>
        <section
          aria-label="Companies"
          aria-busy={!result}
          className={`min-w-0 self-start overflow-hidden rounded-[14px] border ${panel}`}
        >
          {/* `relative` keeps the hidden column heading inside the scroll area. */}
          <div className="relative overflow-x-auto">
            <table className="w-full text-left text-[13px] whitespace-nowrap">
              <thead>
                <tr className={`border-b text-[11px] uppercase ${mutedText} ${divider}`}>
                  <th className="px-4 py-3">Company</th>
                  <th className="px-3 py-3">Type</th>
                  <th className="px-3 py-3">Job board</th>
                  <th className="px-3 py-3">Open jobs</th>
                  <th className="px-3 py-3">Last fetch</th>
                  <th className="px-3 py-3">Active</th>
                  <th className="px-4 py-3">
                    <span className="sr-only">Edit</span>
                  </th>
                </tr>
              </thead>
              <tbody className={`divide-y ${divide}`}>
                {rows.map((company) => (
                  <tr
                    key={company.id}
                    className={
                      editing !== 'new' && editing?.id === company.id
                        ? 'bg-[#2563EB]/15'
                        : undefined
                    }
                  >
                    <td className="px-4 py-3 font-semibold">{company.name}</td>
                    <td className="px-3 py-3">{company.companyType}</td>
                    <td className="px-3 py-3">
                      {company.atsType === 'api' ? (
                        <span className={mutedText}>From a job API</span>
                      ) : (
                        <>
                          {company.slug}
                          {company.site && ` / ${company.site}`}{' '}
                          <span className={`text-[11.5px] ${mutedText}`}>
                            {BOARDS[company.atsType].name}
                          </span>
                        </>
                      )}
                    </td>
                    <td className="px-3 py-3 tabular-nums">{company.openJobs}</td>
                    <td className="px-3 py-3">
                      {company.isFromApi ? '—' : <FetchStatus company={company} />}
                    </td>
                    <td className="px-3 py-3">
                      <Switch
                        theme={theme}
                        label={`${company.isFromApi ? 'Show' : 'Fetch'} jobs from ${company.name}`}
                        checked={company.isActive}
                        onChange={(isActive) => void handleToggle(company, isActive)}
                      />
                    </td>
                    <td className="px-4 py-3 text-right">
                      <button
                        type="button"
                        onClick={() => setEditing(company)}
                        aria-label={`Edit ${company.name}`}
                        className="inline-flex h-7 w-7 cursor-pointer items-center justify-center rounded-lg transition-colors hover:bg-[#7C5CFF]/15"
                      >
                        <Pencil className="h-3.5 w-3.5" />
                      </button>
                    </td>
                  </tr>
                ))}
                {result && rows.length === 0 && (
                  <tr>
                    <td colSpan={7} className={`px-4 py-10 text-center ${mutedText}`}>
                      {result.total === 0 && query.filter === 'All' && !query.search
                        ? 'No companies yet. Add the first one to start fetching jobs.'
                        : 'No companies match.'}
                    </td>
                  </tr>
                )}
                {!result && !error && (
                  <tr>
                    <td colSpan={7} className="px-4 py-10">
                      <Loader2
                        role="status"
                        aria-label="Loading companies"
                        className="mx-auto h-5 w-5 animate-spin text-[#8B6BFF]"
                      />
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
          <Pagination
            theme={theme}
            noun="companies"
            page={query.page}
            pageSize={PAGE_SIZE}
            total={result?.total ?? 0}
            onChange={(page) => setQuery((prev) => ({ ...prev, page }))}
          />
        </section>

        {editing && types && (
          <CompanyForm
            key={editing === 'new' ? 'new' : editing.id}
            theme={theme}
            types={types}
            company={editing === 'new' ? null : editing}
            onClose={() => setEditing(null)}
            onSaved={(company, message) => {
              if (editing === 'new') setVersion((v) => v + 1);
              else replace(company);
              setEditing(null);
              onNotify(message);
            }}
            onDeleted={(name) => {
              setEditing(null);
              setVersion((v) => v + 1);
              onNotify(`${name} is deleted.`);
            }}
          />
        )}
      </div>
    </>
  );
}

function toDraft(company: Company): CompanyDraft {
  return {
    name: company.name,
    atsType: company.atsType,
    slug: company.slug,
    host: company.host,
    site: company.site,
    companyTypeId: company.companyTypeId,
    website: company.website,
    isActive: company.isActive,
  };
}

/** When the company was last fetched, and how many times in a row that has failed. */
function FetchStatus({ company }: { company: Company }) {
  if (!company.lastFetchedAt && company.consecutiveFailures === 0) return <>Not yet</>;
  const failures = company.consecutiveFailures;
  const color =
    failures === 0 ? 'bg-[#22C55E]' : company.isFailing ? 'bg-[#EF4444]' : 'bg-[#F59E0B]';
  return (
    <span className="inline-flex items-center gap-1.5" title={company.lastError ?? undefined}>
      <span aria-hidden="true" className={`h-2 w-2 rounded-full ${color}`} />
      {company.lastFetchedAt ? formatTimeAgo(company.lastFetchedAt) : 'Never worked'}
      {failures > 0 && ` · failed ${failures}×`}
    </span>
  );
}

interface CompanyFormProps {
  theme: Theme;
  types: CompanyType[];
  /** Null when adding. */
  company: Company | null;
  onClose: () => void;
  onSaved: (company: Company, message: string) => void;
  onDeleted: (name: string) => void;
}

type FormErrors = Partial<Record<'name' | 'slug' | 'host' | 'site' | 'website' | 'form', string>>;

function boardErrors({ atsType, slug, host, site }: CompanyBoard): FormErrors {
  const errors: FormErrors = {};
  if (atsType === 'api') return errors;
  if (!BOARDS[atsType].pattern.test(slug)) errors.slug = BOARDS[atsType].slugError;
  if (atsType !== 'workday') return errors;
  if (!WORKDAY_HOST.test(host ?? '')) errors.host = 'Enter the host, like acme.wd5.myworkdayjobs.com';
  if (!ANY_SLUG.test(site ?? '')) errors.site = 'Enter the site: letters, numbers, ., - and _ only.';
  return errors;
}

/** The checks that need no database. The API checks again, and also that the name and slug are free. */
function validate(draft: CompanyDraft): FormErrors {
  const errors = boardErrors(draft);
  if (!draft.name) errors.name = 'Enter the company name.';
  if (draft.website && !/^https?:\/\/\S+\.\S+$/i.test(draft.website))
    errors.website = 'Enter a full address, starting with https://';
  return errors;
}

function CompanyForm({ theme, types, company, onClose, onSaved, onDeleted }: CompanyFormProps) {
  const { input, button, mutedText } = getAdminStyles(theme);
  const [draft, setDraft] = useState<CompanyDraft>(
    company
      ? toDraft(company)
      : {
          name: '',
          atsType: 'greenhouse',
          slug: '',
          host: null,
          site: null,
          companyTypeId: (types.find((type) => type.code === 'product') ?? types[0])?.id ?? 0,
          website: null,
          isActive: true,
        }
  );
  const [errors, setErrors] = useState<FormErrors>({});
  const [busy, setBusy] = useState<'save' | 'check' | 'reset' | 'delete' | null>(null);
  const [slugResult, setSlugResult] = useState<string | null>(null);
  const [confirmingDelete, setConfirmingDelete] = useState(false);
  const isFromApi = draft.atsType === 'api';
  const board = draft.atsType === 'api' ? null : BOARDS[draft.atsType];

  const update = (changes: Partial<CompanyDraft>) => {
    setDraft({ ...draft, ...changes });
    setErrors({});
    if (['atsType', 'slug', 'host', 'site'].some((key) => key in changes)) setSlugResult(null);
  };

  const chooseBoard = (atsType: CompanyBoard['atsType']) => {
    if (atsType === 'api') update({ atsType, slug: company?.slug ?? '' });
    else update({ atsType, slug: isFromApi ? '' : draft.slug });
  };

  /** Runs one request, and shows its error in the form. */
  const run = async (kind: NonNullable<typeof busy>, request: () => Promise<void>) => {
    setBusy(kind);
    try {
      await request();
    } catch (reason) {
      setErrors({ form: errorMessage(reason) });
    }
    setBusy(null);
  };

  const cleaned = (): CompanyDraft => {
    const isWorkday = draft.atsType === 'workday';
    const slug = draft.slug.trim();
    return {
      ...draft,
      name: draft.name.trim(),
      slug: isWorkday || draft.atsType === 'greenhouse' ? slug.toLowerCase() : slug,
      host: isWorkday ? (draft.host ?? '').trim().toLowerCase() : null,
      site: isWorkday ? (draft.site ?? '').trim() : null,
      website: draft.website?.trim() || null,
    };
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const values = cleaned();
    const found = validate(values);
    setErrors(found);
    if (Object.keys(found).length > 0) return;
    void run('save', async () => {
      const saved = await saveCompany(company?.id ?? null, values);
      onSaved(saved, company ? `${saved.name} is saved.` : `${saved.name} is added.`);
    });
  };

  const handleCheck = () => {
    const values = cleaned();
    const found = boardErrors(values);
    setErrors(found);
    if (Object.keys(found).length > 0) return;
    void run('check', async () => {
      const check = await checkSlug(values);
      setSlugResult(
        check.found
          ? `Found on ${board?.name}, with ${check.jobCount} open ${check.jobCount === 1 ? 'job' : 'jobs'}.`
          : `Not found on ${board?.name}${check.error ? `: ${check.error}` : '.'}`
      );
    });
  };

  return (
    <SidePanel theme={theme} title={company ? 'Edit company' : 'Add company'} onClose={onClose}>
      <form noValidate onSubmit={handleSubmit} className="space-y-3.5">
        <TextField
          theme={theme}
          label="Company name"
          value={draft.name}
          onChange={(name) => update({ name })}
          error={errors.name}
        />
        <label className="block text-[12px] font-semibold">
          Company type
          <select
            value={draft.companyTypeId}
            onChange={(e) => update({ companyTypeId: Number(e.target.value) })}
            className={`mt-1 h-[38px] w-full rounded-[9px] border px-3 text-[13px] font-normal focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${input}`}
          >
            {types.map((type) => (
              <option key={type.id} value={type.id}>
                {type.name}
              </option>
            ))}
          </select>
        </label>
        <label className="block text-[12px] font-semibold">
          Job board
          <select
            value={draft.atsType}
            onChange={(e) => chooseBoard(e.target.value as CompanyBoard['atsType'])}
            className={`mt-1 h-[38px] w-full rounded-[9px] border px-3 text-[13px] font-normal focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${input}`}
          >
            {company?.isFromApi && <option value="api">None, from a job API</option>}
            {BOARD_TYPES.map((type) => (
              <option key={type} value={type}>
                {BOARDS[type].name}
              </option>
            ))}
          </select>
        </label>
        {!board ? (
          <p className={`text-[12px] ${mutedText}`}>
            A job search API brought this company. Its type is “Other” until you choose one: jobs of
            type “Other” go to every user with a matching role. To read its own board instead, choose
            the job board it uses.
          </p>
        ) : (
          <div>
            <div className="space-y-3.5">
              {draft.atsType === 'workday' && (
                <TextField
                  theme={theme}
                  label="Workday host"
                  value={draft.host ?? ''}
                  onChange={(host) => update({ host })}
                  hint="For example acme.wd5.myworkdayjobs.com"
                  error={errors.host}
                />
              )}
              <TextField
                theme={theme}
                label={board.slugLabel}
                value={draft.slug}
                onChange={(slug) => update({ slug })}
                hint={board.hint}
                error={errors.slug}
              />
              {draft.atsType === 'workday' && (
                <TextField
                  theme={theme}
                  label="Workday site"
                  value={draft.site ?? ''}
                  onChange={(site) => update({ site })}
                  hint="The part of the address after the host and the language, for example “Careers”."
                  error={errors.site}
                />
              )}
            </div>
            <div className="mt-1.5 flex items-center gap-2">
              <button
                type="button"
                onClick={handleCheck}
                disabled={busy !== null}
                className={`h-7 shrink-0 cursor-pointer rounded-[7px] border px-3 text-[12px] font-semibold disabled:opacity-60 ${button}`}
              >
                {busy === 'check' ? 'Checking…' : 'Check board'}
              </button>
              {slugResult && (
                <p role="status" className={`text-[11.5px] ${mutedText}`}>
                  {slugResult}
                </p>
              )}
            </div>
          </div>
        )}
        <TextField
          theme={theme}
          label="Website (optional)"
          value={draft.website ?? ''}
          onChange={(website) => update({ website })}
          placeholder="https://"
          error={errors.website}
        />
        <div className="flex items-center justify-between gap-3">
          <div>
            <p className="text-[12.5px] font-semibold">Active</p>
            <p className={`text-[11.5px] ${mutedText}`}>
              {isFromApi ? 'Off hides its jobs and brings no new ones' : 'Fetch jobs automatically'}
            </p>
          </div>
          <Switch
            theme={theme}
            label="Active"
            checked={draft.isActive}
            onChange={(isActive) => update({ isActive })}
          />
        </div>

        {company && company.consecutiveFailures > 0 && (
          <div className={`rounded-[10px] border p-3 text-[12px] ${button}`}>
            <p className="font-semibold">
              Failed {company.consecutiveFailures}{' '}
              {company.consecutiveFailures === 1 ? 'time' : 'times'} in a row
            </p>
            {company.lastError && (
              <p className={`mt-0.5 break-words ${mutedText}`}>{company.lastError}</p>
            )}
            <button
              type="button"
              disabled={busy !== null}
              onClick={() =>
                void run('reset', async () => {
                  const saved = await resetCompanyFailures(company.id);
                  onSaved(saved, `The failures of ${saved.name} are reset.`);
                })
              }
              className="mt-2 cursor-pointer font-semibold text-[#3B82F6] hover:underline disabled:opacity-60"
            >
              Reset the count, the cause is fixed
            </button>
          </div>
        )}

        {errors.form && (
          <p role="alert" className="text-[12px] font-medium text-[#F87171]">
            {errors.form}
          </p>
        )}

        <div className="flex flex-wrap items-center justify-end gap-2 pt-1">
          {company && (
            <button
              type="button"
              onClick={() => setConfirmingDelete(true)}
              disabled={busy !== null}
              className="mr-auto h-[34px] cursor-pointer rounded-[8px] px-2 text-[12.5px] font-semibold text-[#F87171] hover:bg-[#EF4444]/10 disabled:opacity-60"
            >
              Delete
            </button>
          )}
          <button
            type="button"
            onClick={onClose}
            className={`h-[34px] cursor-pointer rounded-[8px] border px-3.5 text-[12.5px] font-semibold ${button}`}
          >
            Cancel
          </button>
          <button
            type="submit"
            disabled={busy !== null}
            className="h-[34px] cursor-pointer rounded-[8px] bg-[#2563EB] px-4 text-[12.5px] font-semibold text-white hover:bg-[#1D4ED8] disabled:opacity-60"
          >
            {busy === 'save' ? 'Saving…' : 'Save'}
          </button>
        </div>
      </form>

      {company && confirmingDelete && (
        <Dialog
          labelledBy="delete-company-title"
          onClose={() => setConfirmingDelete(false)}
          className="max-w-[440px] p-6"
        >
          <h2 id="delete-company-title" className="text-[17px] font-extrabold text-[#111318]">
            Delete {company.name}?
          </h2>
          <p className="mt-2 text-[13.5px] leading-relaxed text-[#5C6375]">
            Its {company.openJobs} open {company.openJobs === 1 ? 'job' : 'jobs'} and all its older
            jobs are deleted too, also from the lists of users who saved them. This cannot be
            undone. To stop fetching it, set it to inactive instead.
          </p>
          <div className="mt-5 flex justify-end gap-2">
            <button
              type="button"
              onClick={() => setConfirmingDelete(false)}
              className="h-9 cursor-pointer rounded-lg px-4 text-[13px] font-semibold text-[#555C6E] hover:bg-[#F3F4F8]"
            >
              Cancel
            </button>
            <button
              type="button"
              disabled={busy !== null}
              onClick={() =>
                void run('delete', async () => {
                  setConfirmingDelete(false);
                  await deleteCompany(company.id);
                  onDeleted(company.name);
                })
              }
              className="h-9 cursor-pointer rounded-lg bg-[#DC2626] px-4 text-[13px] font-semibold text-white hover:bg-[#B91C1C]"
            >
              Delete company
            </button>
          </div>
        </Dialog>
      )}
    </SidePanel>
  );
}
