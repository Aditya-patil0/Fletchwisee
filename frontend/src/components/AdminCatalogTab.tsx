import { useState } from 'react';
import type { Theme } from '../lib/theme';
import { AdminCompanies, type CompanyFilter } from './AdminCompanies';
import { FilterChips } from './AdminControls';
import { AdminRoles } from './AdminRoles';

interface AdminCatalogTabProps {
  theme: Theme;
  /** Filter to open the companies with. */
  initialFilter: CompanyFilter;
  onNotify: (message: string) => void;
}

const SECTIONS = ['Companies', 'Roles'] as const;
type Section = (typeof SECTIONS)[number];

/** Companies to fetch jobs from, and the roles those jobs are matched to. Each loads its own data. */
export function AdminCatalogTab({ theme, initialFilter, onNotify }: AdminCatalogTabProps) {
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
        <AdminCompanies theme={theme} initialFilter={initialFilter} onNotify={onNotify} />
      ) : (
        <AdminRoles theme={theme} onNotify={onNotify} />
      )}
    </>
  );
}
