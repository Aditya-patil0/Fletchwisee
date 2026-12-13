import React, { useEffect, useState } from 'react';
import { Loader2, Plus } from 'lucide-react';
import {
  deleteRole,
  getRoles,
  rebuildRoleMatches,
  saveRole,
  type Backfill,
  type Role,
  type RoleDraft,
} from '../api/admin';
import { errorMessage } from '../api/client';
import { getAdminStyles, type Theme } from '../lib/theme';
import { SearchBox, SidePanel, Switch, TextField } from './AdminControls';

interface AdminRolesProps {
  theme: Theme;
  onNotify: (message: string) => void;
}

/** "Matches rebuilt: 12 added, 3 removed." */
function describeBackfill(backfill: Backfill | null): string {
  if (!backfill) return '';
  return ` Matches of recent jobs rebuilt: ${backfill.added} added, ${backfill.removed} removed.`;
}

/** The job roles, and the phrases that decide which job titles match each one. */
export function AdminRoles({ theme, onNotify }: AdminRolesProps) {
  const { panel, mutedText, divide } = getAdminStyles(theme);
  const [roles, setRoles] = useState<Role[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [search, setSearch] = useState('');
  // The role in the form, 'new' for an empty form, or null when it is closed.
  const [editing, setEditing] = useState<number | 'new' | null>(null);

  const load = () =>
    getRoles().then(
      (loaded) => {
        setRoles(loaded);
        setError(null);
      },
      (reason) => setError(errorMessage(reason))
    );

  useEffect(() => {
    let ignore = false;
    getRoles().then(
      (loaded) => !ignore && setRoles(loaded),
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, []);

  const query = search.trim().toLowerCase();
  const matches = (roles ?? []).filter((role) =>
    `${role.name} ${role.titleKeywords.join(' ')}`.toLowerCase().includes(query)
  );
  const editingRole = roles?.find((role) => role.id === editing) ?? null;

  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <SearchBox theme={theme} label="Search roles" value={search} onChange={setSearch} />
        <button
          type="button"
          onClick={() => setEditing('new')}
          disabled={!roles}
          className="inline-flex h-9 cursor-pointer items-center gap-1.5 rounded-[9px] bg-[#2563EB] px-4 text-[12.5px] font-semibold whitespace-nowrap text-white transition-colors hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-60 sm:ml-auto"
        >
          <Plus className="h-4 w-4" />
          Add role
        </button>
      </div>

      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#F87171]">
          {error}
        </p>
      )}

      <div className={`grid grid-cols-1 gap-4 ${editing ? 'xl:grid-cols-[1fr_340px]' : ''}`}>
        <section
          aria-label="Roles"
          aria-busy={!roles}
          className={`min-w-0 self-start rounded-[14px] border p-2 ${panel}`}
        >
          {!roles && !error && (
            <Loader2
              role="status"
              aria-label="Loading roles"
              className="mx-auto my-10 h-5 w-5 animate-spin text-[#8B6BFF]"
            />
          )}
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
                    <span className="flex items-center gap-2 text-[13.5px] font-bold">
                      {role.name}
                      {!role.isActive && (
                        <span className="rounded-full bg-[#7C5CFF]/20 px-2 py-px text-[10.5px] font-semibold">
                          Inactive
                        </span>
                      )}
                    </span>
                    <span className={`mt-0.5 block truncate text-[12px] ${mutedText}`}>
                      {role.titleKeywords.join(' · ')}
                    </span>
                  </span>
                  <span
                    className={`shrink-0 text-right text-[12px] font-semibold tabular-nums ${mutedText}`}
                  >
                    {role.matchedLast24h} jobs in 24 h
                    <span className="block font-normal">
                      {role.followers} {role.followers === 1 ? 'follower' : 'followers'}
                    </span>
                  </span>
                </button>
              </li>
            ))}
          </ul>
          {roles && matches.length === 0 && (
            <p className={`px-4 py-10 text-center text-[13px] ${mutedText}`}>No roles match.</p>
          )}
        </section>

        {editing && roles && (
          <RoleForm
            key={editing}
            theme={theme}
            role={editingRole}
            onClose={() => setEditing(null)}
            onSaved={(saved, message) => {
              setEditing(null);
              onNotify(message);
              // The numbers of other roles do not change, but a new role needs its place in the order.
              setRoles((prev) =>
                prev?.some((role) => role.id === saved.id)
                  ? prev.map((role) => (role.id === saved.id ? saved : role))
                  : prev
              );
              if (editing === 'new') void load();
            }}
            onDeleted={(name) => {
              setEditing(null);
              setRoles((prev) => prev?.filter((role) => role.id !== editing) ?? null);
              onNotify(`${name} is deleted.`);
            }}
          />
        )}
      </div>
    </>
  );
}

interface RoleFormProps {
  theme: Theme;
  /** Null when adding. */
  role: Role | null;
  onClose: () => void;
  onSaved: (role: Role, message: string) => void;
  onDeleted: (name: string) => void;
}

/** Splits on commas, in lower case and without repeats. Matching ignores case. */
function parseKeywords(text: string): string[] {
  const keywords = text.split(',').map((keyword) => keyword.trim().toLowerCase());
  return [...new Set(keywords.filter(Boolean))];
}

function RoleForm({ theme, role, onClose, onSaved, onDeleted }: RoleFormProps) {
  const { button, mutedText } = getAdminStyles(theme);
  const [name, setName] = useState(role?.name ?? '');
  const [keywords, setKeywords] = useState(role?.titleKeywords.join(', ') ?? '');
  const [isActive, setIsActive] = useState(role?.isActive ?? true);
  const [errors, setErrors] = useState<{ name?: string; keywords?: string; form?: string }>({});
  const [busy, setBusy] = useState(false);
  const [confirmingDelete, setConfirmingDelete] = useState(false);

  /** Runs one request, and shows its error in the form. */
  const run = async (request: () => Promise<void>) => {
    setBusy(true);
    try {
      await request();
    } catch (reason) {
      setErrors({ form: errorMessage(reason) });
    }
    setBusy(false);
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const draft: RoleDraft = {
      name: name.trim(),
      titleKeywords: parseKeywords(keywords),
      isActive,
    };
    const found: typeof errors = {};
    if (!draft.name) found.name = 'Enter the role name.';
    // A role without keywords would never match a job.
    if (draft.titleKeywords.length === 0) found.keywords = 'Enter at least one keyword.';
    setErrors(found);
    if (Object.keys(found).length > 0) return;
    void run(async () => {
      const saved = await saveRole(role?.id ?? null, draft);
      onSaved(
        saved.role,
        `${saved.role.name} is ${role ? 'saved' : 'added'}.${describeBackfill(saved.backfill)}`
      );
    });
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
          hint="Separate with commas. A job matches when its title contains any of them. Saving matches the jobs of the last 48 hours again."
          error={errors.keywords}
        />
        <div className="flex items-center justify-between gap-3">
          <div>
            <p className="text-[12.5px] font-semibold">Active</p>
            <p className={`text-[11.5px] ${mutedText}`}>Users can choose it, and jobs match it</p>
          </div>
          <Switch theme={theme} label="Active" checked={isActive} onChange={setIsActive} />
        </div>

        {role && (
          <button
            type="button"
            disabled={busy}
            onClick={() =>
              void run(async () => {
                const saved = await rebuildRoleMatches(role.id);
                onSaved(saved.role, `${saved.role.name}:${describeBackfill(saved.backfill)}`);
              })
            }
            className="cursor-pointer text-[12px] font-semibold text-[#3B82F6] hover:underline disabled:opacity-60"
          >
            Match recent jobs again
          </button>
        )}

        {confirmingDelete && (
          <p role="status" className={`text-[12px] ${mutedText}`}>
            Deleting cannot be undone. A role that users follow cannot be deleted; set it to
            inactive instead.
          </p>
        )}

        {errors.form && (
          <p role="alert" className="text-[12px] font-medium text-[#F87171]">
            {errors.form}
          </p>
        )}

        <div className="flex flex-wrap items-center justify-end gap-2 pt-1">
          {role && (
            <button
              type="button"
              disabled={busy}
              onClick={() =>
                confirmingDelete
                  ? void run(async () => {
                      await deleteRole(role.id);
                      onDeleted(role.name);
                    })
                  : setConfirmingDelete(true)
              }
              className="mr-auto h-[34px] cursor-pointer rounded-[8px] px-2 text-[12.5px] font-semibold text-[#F87171] hover:bg-[#EF4444]/10 disabled:opacity-60"
            >
              {confirmingDelete ? 'Delete for good' : 'Delete'}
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
            disabled={busy}
            className="h-[34px] cursor-pointer rounded-[8px] bg-[#2563EB] px-4 text-[12.5px] font-semibold text-white hover:bg-[#1D4ED8] disabled:opacity-60"
          >
            {busy ? 'Saving…' : 'Save'}
          </button>
        </div>
      </form>
    </SidePanel>
  );
}
