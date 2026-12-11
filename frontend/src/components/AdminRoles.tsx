import React, { useState } from 'react';
import { Plus } from 'lucide-react';
import type { AdminRole } from '../data/adminData';
import { getAdminStyles, type Theme } from '../lib/theme';
import { SearchBox, SidePanel, TextField } from './AdminControls';

export type RoleDraft = Pick<AdminRole, 'name' | 'titleKeywords'>;

interface AdminRolesProps {
  theme: Theme;
  roles: AdminRole[];
  /** `id` is null for a new role. */
  onSave: (id: number | null, draft: RoleDraft) => void;
}

/** The job roles, and the phrases that decide which job titles match each one. */
export function AdminRoles({ theme, roles, onSave }: AdminRolesProps) {
  const { panel, mutedText, divide } = getAdminStyles(theme);
  const [search, setSearch] = useState('');
  // The role in the form, 'new' for an empty form, or null when it is closed.
  const [editing, setEditing] = useState<number | 'new' | null>(null);

  const query = search.trim().toLowerCase();
  const matches = roles.filter((role) =>
    `${role.name} ${role.titleKeywords.join(' ')}`.toLowerCase().includes(query)
  );

  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <SearchBox theme={theme} label="Search roles" value={search} onChange={setSearch} />
        <button
          type="button"
          onClick={() => setEditing('new')}
          className="inline-flex h-9 cursor-pointer items-center gap-1.5 rounded-[9px] bg-[#2563EB] px-4 text-[12.5px] font-semibold whitespace-nowrap text-white transition-colors hover:bg-[#1D4ED8] sm:ml-auto"
        >
          <Plus className="h-4 w-4" />
          Add role
        </button>
      </div>

      <div className={`grid grid-cols-1 gap-4 ${editing ? 'xl:grid-cols-[1fr_340px]' : ''}`}>
        <section
          aria-label="Roles"
          className={`min-w-0 self-start rounded-[14px] border p-2 ${panel}`}
        >
          <ul className={`divide-y ${divide}`}>
            {matches.map((role) => (
              <li key={role.id}>
                <button
                  type="button"
                  aria-label={`Edit ${role.name}`}
                  onClick={() => setEditing(role.id)}
                  className={`flex w-full cursor-pointer items-center justify-between gap-3 rounded-[10px] px-3 py-3 text-left transition-colors hover:bg-[#7C5CFF]/10 ${
                    editing === role.id ? 'bg-[#2563EB]/15' : ''
                  }`}
                >
                  <span className="min-w-0">
                    <span className="block text-[13.5px] font-bold">{role.name}</span>
                    <span className={`mt-0.5 block truncate text-[12px] ${mutedText}`}>
                      {role.titleKeywords.join(' · ')}
                    </span>
                  </span>
                  <span className={`shrink-0 text-[12px] font-semibold tabular-nums ${mutedText}`}>
                    {role.matchedToday} jobs today
                  </span>
                </button>
              </li>
            ))}
          </ul>
          {matches.length === 0 && (
            <p className={`px-4 py-10 text-center text-[13px] ${mutedText}`}>No roles match.</p>
          )}
        </section>

        {editing && (
          <RoleForm
            key={editing}
            theme={theme}
            roles={roles}
            role={roles.find((role) => role.id === editing) ?? null}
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

interface RoleFormProps {
  theme: Theme;
  roles: AdminRole[];
  /** Null when adding. */
  role: AdminRole | null;
  onClose: () => void;
  onSave: (draft: RoleDraft) => void;
}

/** Splits on commas, in lower case and without repeats. Matching ignores case. */
function parseKeywords(text: string): string[] {
  const keywords = text.split(',').map((keyword) => keyword.trim().toLowerCase());
  return [...new Set(keywords.filter(Boolean))];
}

function RoleForm({ theme, roles, role, onClose, onSave }: RoleFormProps) {
  const { button } = getAdminStyles(theme);
  const [name, setName] = useState(role?.name ?? '');
  const [keywords, setKeywords] = useState(role?.titleKeywords.join(', ') ?? '');
  const [errors, setErrors] = useState<{ name?: string; keywords?: string }>({});

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const cleanName = name.trim();
    const titleKeywords = parseKeywords(keywords);
    const isTaken = roles.some(
      (other) => other.id !== role?.id && other.name.toLowerCase() === cleanName.toLowerCase()
    );
    const found: typeof errors = {};
    if (!cleanName) found.name = 'Enter the role name.';
    else if (isTaken) found.name = 'This role already exists.';
    // A role without keywords would never match a job.
    if (titleKeywords.length === 0) found.keywords = 'Enter at least one keyword.';
    setErrors(found);
    if (Object.keys(found).length === 0) onSave({ name: cleanName, titleKeywords });
  };

  return (
    <SidePanel theme={theme} title={role ? 'Edit role' : 'Add role'} onClose={onClose}>
      <form noValidate onSubmit={handleSubmit} className="space-y-3.5">
        <TextField
          theme={theme}
          label="Role name"
          value={name}
          onChange={(value) => {
            setName(value);
            setErrors({});
          }}
          error={errors.name}
        />
        <TextField
          theme={theme}
          multiline
          label="Title keywords"
          value={keywords}
          onChange={(value) => {
            setKeywords(value);
            setErrors({});
          }}
          hint="Separate with commas. A job matches when its title contains any of them."
          error={errors.keywords}
        />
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
