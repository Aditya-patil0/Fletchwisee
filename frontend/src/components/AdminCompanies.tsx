import React, { useState } from 'react';
import { Pencil, Plus } from 'lucide-react';
import { COMPANY_TYPES, isFailing, type AdminCompany, type CompanyType } from '../data/adminData';
import { getPageRange } from '../lib/pagination';
import { getAdminStyles, type Theme } from '../lib/theme';
import {
  FilterChips,
  Pagination,
  SearchBox,
  SidePanel,
  Switch,
  TextField,
} from './AdminControls';

const FILTERS = ['All', ...COMPANY_TYPES, 'Failing', 'Inactive'] as const;
export type CompanyFilter = (typeof FILTERS)[number];

/** What the form edits. The rest of a company comes from the fetch worker. */
export type CompanyDraft = Pick<AdminCompany, 'name' | 'type' | 'slug' | 'website' | 'active'>;

interface AdminCompaniesProps {
  theme: Theme;
  companies: AdminCompany[];
  initialFilter: CompanyFilter;
  /** `id` is null for a new company. */
  onSave: (id: number | null, draft: CompanyDraft) => void;
}

const PAGE_SIZE = 5;

const EMPTY_DRAFT: CompanyDraft = { name: '', type: 'Product', slug: '', website: '', active: true };

function matchesFilter(company: AdminCompany, filter: CompanyFilter): boolean {
  if (filter === 'All') return true;
  if (filter === 'Failing') return isFailing(company);
  if (filter === 'Inactive') return !company.active;
  return company.type === filter;
}

/** The companies jobs are fetched from. */
export function AdminCompanies({ theme, companies, initialFilter, onSave }: AdminCompaniesProps) {
  const { panel, mutedText, divider, divide } = getAdminStyles(theme);
  const [search, setSearch] = useState('');
  const [filter, setFilter] = useState<CompanyFilter>(initialFilter);
  const [page, setPage] = useState(1);
  // The company in the form, 'new' for an empty form, or null when it is closed.
  const [editing, setEditing] = useState<number | 'new' | null>(null);

  const query = search.trim().toLowerCase();
  const matches = companies.filter(
    (company) =>
      matchesFilter(company, filter) &&
      `${company.name} ${company.slug}`.toLowerCase().includes(query)
  );
  const { start } = getPageRange(page, PAGE_SIZE, matches.length);

  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <SearchBox
          theme={theme}
          label="Search companies"
          value={search}
          onChange={(value) => {
            setSearch(value);
            setPage(1);
          }}
        />
        <FilterChips
          theme={theme}
          label="Filter companies"
          options={FILTERS}
          value={filter}
          onChange={(value) => {
            setFilter(value);
            setPage(1);
          }}
        />
        <button
          type="button"
          onClick={() => setEditing('new')}
          className="inline-flex h-9 cursor-pointer items-center gap-1.5 rounded-[9px] bg-[#2563EB] px-4 text-[12.5px] font-semibold whitespace-nowrap text-white transition-colors hover:bg-[#1D4ED8] sm:ml-auto"
        >
          <Plus className="h-4 w-4" />
          Add company
        </button>
      </div>

      <div className={`grid grid-cols-1 gap-4 ${editing ? 'xl:grid-cols-[1fr_320px]' : ''}`}>
        <section
          aria-label="Companies"
          className={`min-w-0 self-start overflow-hidden rounded-[14px] border ${panel}`}
        >
          {/* `relative` keeps the hidden column heading inside the scroll area. */}
          <div className="relative overflow-x-auto">
            <table className="w-full text-left text-[13px] whitespace-nowrap">
              <thead>
                <tr className={`border-b text-[11px] uppercase ${mutedText} ${divider}`}>
                  <th className="px-4 py-3">Company</th>
                  <th className="px-3 py-3">Type</th>
                  <th className="px-3 py-3">Greenhouse board</th>
                  <th className="px-3 py-3">Open jobs</th>
                  <th className="px-3 py-3">Last fetch</th>
                  <th className="px-3 py-3">Active</th>
                  <th className="px-4 py-3">
                    <span className="sr-only">Edit</span>
                  </th>
                </tr>
              </thead>
              <tbody className={`divide-y ${divide}`}>
                {matches.slice(start, start + PAGE_SIZE).map((company) => (
                  <tr
                    key={company.id}
                    className={editing === company.id ? 'bg-[#2563EB]/15' : undefined}
                  >
                    <td className="px-4 py-3 font-semibold">{company.name}</td>
                    <td className="px-3 py-3">{company.type}</td>
                    <td className="px-3 py-3">{company.slug}</td>
                    <td className="px-3 py-3 tabular-nums">{company.openJobs}</td>
                    <td className="px-3 py-3">
                      <FetchStatus company={company} />
                    </td>
                    <td className="px-3 py-3">
                      <Switch
                        theme={theme}
                        label={`Fetch jobs from ${company.name}`}
                        checked={company.active}
                        onChange={(active) => onSave(company.id, { ...company, active })}
                      />
                    </td>
                    <td className="px-4 py-3 text-right">
                      <button
                        type="button"
                        onClick={() => setEditing(company.id)}
                        aria-label={`Edit ${company.name}`}
                        className="inline-flex h-7 w-7 cursor-pointer items-center justify-center rounded-lg transition-colors hover:bg-[#7C5CFF]/15"
                      >
                        <Pencil className="h-3.5 w-3.5" />
                      </button>
                    </td>
                  </tr>
                ))}
                {matches.length === 0 && (
                  <tr>
                    <td colSpan={7} className={`px-4 py-10 text-center ${mutedText}`}>
                      No companies match.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
          <Pagination
            theme={theme}
            noun="companies"
            page={page}
            pageSize={PAGE_SIZE}
            total={matches.length}
            onChange={setPage}
          />
        </section>

        {editing && (
          <CompanyForm
            key={editing}
            theme={theme}
            companies={companies}
            company={companies.find((company) => company.id === editing) ?? null}
            onClose={() => setEditing(null)}
            onSave={(draft) => {
              onSave(editing === 'new' ? null : editing, draft);
              setEditing(null);
            }}
          />
        )}
      </div>
    </>
  );
}

/** When the company was last fetched, and how many times in a row that has failed. */
function FetchStatus({ company }: { company: AdminCompany }) {
  if (!company.lastFetch) return <>Not yet</>;
  const failures = company.consecutiveFailures;
  const color = failures === 0 ? 'bg-[#22C55E]' : isFailing(company) ? 'bg-[#EF4444]' : 'bg-[#F59E0B]';
  return (
    <span className="inline-flex items-center gap-1.5">
      <span aria-hidden="true" className={`h-2 w-2 rounded-full ${color}`} />
      {company.lastFetch}
      {failures > 0 && ` · failed ${failures}×`}
    </span>
  );
}

interface CompanyFormProps {
  theme: Theme;
  companies: AdminCompany[];
  /** Null when adding. */
  company: AdminCompany | null;
  onClose: () => void;
  onSave: (draft: CompanyDraft) => void;
}

type FormErrors = Partial<Record<'name' | 'slug' | 'website', string>>;

/** Same rules as the `companies` table: the name and the board slug are both unique. */
function validate(draft: CompanyDraft, others: AdminCompany[]): FormErrors {
  const errors: FormErrors = {};
  if (!draft.name) errors.name = 'Enter the company name.';
  else if (others.some((other) => other.name.toLowerCase() === draft.name.toLowerCase()))
    errors.name = 'This company is already in the catalog.';

  if (!/^[a-z0-9_-]+$/.test(draft.slug))
    errors.slug = 'Enter the board slug: letters, numbers, - and _ only.';
  else if (others.some((other) => other.slug === draft.slug))
    errors.slug = 'Another company uses this board.';

  if (draft.website && !/^https?:\/\/\S+\.\S+$/i.test(draft.website))
    errors.website = 'Enter a full address, starting with https://';
  return errors;
}

function CompanyForm({ theme, companies, company, onClose, onSave }: CompanyFormProps) {
  const { input, button, mutedText } = getAdminStyles(theme);
  const [draft, setDraft] = useState<CompanyDraft>(company ?? EMPTY_DRAFT);
  const [errors, setErrors] = useState<FormErrors>({});

  const update = (changes: Partial<CompanyDraft>) => {
    setDraft({ ...draft, ...changes });
    setErrors({});
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const cleaned: CompanyDraft = {
      name: draft.name.trim(),
      type: draft.type,
      slug: draft.slug.trim().toLowerCase(),
      website: draft.website.trim(),
      active: draft.active,
    };
    const found = validate(
      cleaned,
      companies.filter((other) => other.id !== company?.id)
    );
    setErrors(found);
    if (Object.keys(found).length === 0) onSave(cleaned);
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
            value={draft.type}
            onChange={(e) => update({ type: e.target.value as CompanyType })}
            className={`mt-1 h-[38px] w-full rounded-[9px] border px-3 text-[13px] font-normal focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${input}`}
          >
            {COMPANY_TYPES.map((type) => (
              <option key={type}>{type}</option>
            ))}
          </select>
        </label>
        <TextField
          theme={theme}
          label="Greenhouse board slug"
          value={draft.slug}
          onChange={(slug) => update({ slug })}
          hint="The last part of boards.greenhouse.io/…"
          error={errors.slug}
        />
        <TextField
          theme={theme}
          label="Website (optional)"
          value={draft.website}
          onChange={(website) => update({ website })}
          placeholder="https://"
          error={errors.website}
        />
        <div className="flex items-center justify-between gap-3">
          <div>
            <p className="text-[12.5px] font-semibold">Active</p>
            <p className={`text-[11.5px] ${mutedText}`}>Fetch jobs automatically</p>
          </div>
          <Switch
            theme={theme}
            label="Active"
            checked={draft.active}
            onChange={(active) => update({ active })}
          />
        </div>
        <div className="flex justify-end gap-2 pt-1">
          <button
            type="button"
            onClick={onClose}
            className={`h-[34px] cursor-pointer rounded-[8px] border px-3.5 text-[12.5px] font-semibold ${button}`}
          >
            Cancel
          </button>
          <button
            type="submit"
            className="h-[34px] cursor-pointer rounded-[8px] bg-[#2563EB] px-4 text-[12.5px] font-semibold text-white hover:bg-[#1D4ED8]"
          >
            Save
          </button>
        </div>
      </form>
    </SidePanel>
  );
}
