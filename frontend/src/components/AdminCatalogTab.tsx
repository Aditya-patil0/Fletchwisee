import { useState } from 'react';
import type { AdminCompany, AdminRole } from '../data/adminData';
import type { Theme } from '../lib/theme';
import { AdminCompanies, type CompanyDraft, type CompanyFilter } from './AdminCompanies';
import { FilterChips } from './AdminControls';
import { AdminRoles, type RoleDraft } from './AdminRoles';

interface AdminCatalogTabProps {
  theme: Theme;
  companies: AdminCompany[];
  roles: AdminRole[];
  /** Filter to open the companies with. */
  initialFilter: CompanyFilter;
  onSaveCompany: (id: number | null, draft: CompanyDraft) => void;
  onSaveRole: (id: number | null, draft: RoleDraft) => void;
}

const SECTIONS = ['Companies', 'Roles'] as const;
type Section = (typeof SECTIONS)[number];

/** Companies to fetch jobs from, and the roles those jobs are matched to. */
export function AdminCatalogTab({
  theme,
  companies,
  roles,
  initialFilter,
  onSaveCompany,
  onSaveRole,
}: AdminCatalogTabProps) {
  const [section, setSection] = useState<Section>('Companies');
  return (
    <>
      <div className="flex flex-wrap items-center gap-4">
        <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">Catalog</h1>
        <FilterChips<Section>
          theme={theme}
          label="Catalog section"
          options={SECTIONS}
          value={section}
          onChange={setSection}
        />
      </div>
      {section === 'Companies' ? (
        <AdminCompanies
          theme={theme}
          companies={companies}
          initialFilter={initialFilter}
          onSave={onSaveCompany}
        />
      ) : (
        <AdminRoles theme={theme} roles={roles} onSave={onSaveRole} />
      )}
    </>
  );
}
