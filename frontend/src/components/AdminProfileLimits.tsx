import { useEffect, useState } from 'react';
import { Loader2 } from 'lucide-react';
import { getLimits, saveLimits, type LimitsAnswer } from '../api/admin';
import { errorMessage } from '../api/client';
import type { ProfileLimits } from '../data/limits';
import { getAdminStyles, type Theme } from '../lib/theme';
import { TextField } from './AdminControls';

interface AdminProfileLimitsProps {
  theme: Theme;
  onNotify: (message: string) => void;
}

// What each limit means for a user, in the order the profile asks for them.
const FIELDS: { key: keyof ProfileLimits; label: string; hint: string }[] = [
  { key: 'skillsMin', label: 'Fewest top skills', hint: 'A user must add at least this many skills.' },
  { key: 'skillsMax', label: 'Most top skills', hint: 'A user cannot add more skills than this.' },
  { key: 'locationsMax', label: 'Most preferred cities', hint: 'Cities a user can choose for Hybrid or Onsite jobs.' },
  { key: 'dreamCompaniesMax', label: 'Most dream companies', hint: 'Companies a user can list on their profile.' },
];

type Draft = Record<keyof ProfileLimits, string>;

function toDraft(limits: ProfileLimits): Draft {
  return {
    skillsMin: String(limits.skillsMin),
    skillsMax: String(limits.skillsMax),
    locationsMax: String(limits.locationsMax),
    dreamCompaniesMax: String(limits.dreamCompaniesMax),
  };
}

/** The number a field holds, or null when it is empty or not a whole number. */
function parse(value: string): number | null {
  return /^\d+$/.test(value.trim()) ? Number(value.trim()) : null;
}

/**
 * How much a user may enter in the profile. The API checks these when the answers are saved, and the profile forms
 * read them from the dashboard, so a change shows on the user's next load.
 */
export function AdminProfileLimits({ theme, onNotify }: AdminProfileLimitsProps) {
  const { panel, mutedText, button } = getAdminStyles(theme);
  const [answer, setAnswer] = useState<LimitsAnswer | null>(null);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let ignore = false;
    getLimits().then(
      (loaded) => {
        if (ignore) return;
        setAnswer(loaded);
        setDraft(toDraft(loaded.limits));
      },
      (reason) => !ignore && setLoadError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, []);

  if (loadError) {
    return (
      <p role="alert" className="text-[13px] text-[#E11D48]">
        {loadError}
      </p>
    );
  }
  if (!answer || !draft) {
    return (
      <div role="status" className={`flex items-center gap-2 text-[13px] ${mutedText}`}>
        <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" /> Loading limits…
      </div>
    );
  }

  const values = Object.fromEntries(FIELDS.map(({ key }) => [key, parse(draft[key])])) as Record<
    keyof ProfileLimits,
    number | null
  >;
  // Each field says what is wrong with it, from the range the API gave.
  const errors: Partial<Record<keyof ProfileLimits, string>> = {};
  for (const { key } of FIELDS) {
    const value = values[key];
    if (value === null || value < answer.min[key] || value > answer.max[key]) {
      errors[key] = `Enter a whole number from ${answer.min[key]} to ${answer.max[key]}.`;
    }
  }
  if (!errors.skillsMin && !errors.skillsMax && values.skillsMin! > values.skillsMax!) {
    errors.skillsMax = 'This cannot be less than the fewest skills.';
  }
  const valid = Object.keys(errors).length === 0;
  const changed = FIELDS.some(({ key }) => values[key] !== answer.limits[key]);
  const isDefault = FIELDS.every(({ key }) => values[key] === answer.defaults[key]);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!valid || busy) return;
    setBusy(true);
    setSaveError(null);
    try {
      const saved = await saveLimits(values as ProfileLimits);
      setAnswer(saved);
      setDraft(toDraft(saved.limits));
      onNotify('Profile limits saved');
    } catch (reason) {
      setSaveError(errorMessage(reason));
    } finally {
      setBusy(false);
    }
  };

  return (
    <section aria-labelledby="profile-limits-title" className="mt-4">
      <div>
        <h2 id="profile-limits-title" className="text-[16px] font-extrabold tracking-[-0.02em]">
          Profile limits
        </h2>
        <p className={`mt-1 text-[12.5px] ${mutedText}`}>
          How much a user may enter in the profile. A change applies at once to new saves; answers users
          already saved are not touched, and they only meet the new limit when they edit that part again.
        </p>
      </div>

      <form onSubmit={submit} noValidate className={`mt-4 max-w-[640px] rounded-[14px] border p-5 ${panel}`}>
        <div className="grid gap-4 sm:grid-cols-2">
          {FIELDS.map(({ key, label, hint }) => (
            <TextField
              key={key}
              theme={theme}
              label={label}
              value={draft[key]}
              onChange={(value) => setDraft({ ...draft, [key]: value })}
              hint={`${hint} Default ${answer.defaults[key]}.`}
              error={errors[key]}
            />
          ))}
        </div>

        {saveError && (
          <p role="alert" className="mt-4 text-[12.5px] text-[#E11D48]">
            {saveError}
          </p>
        )}

        <div className="mt-5 flex flex-wrap justify-end gap-2">
          <button
            type="button"
            disabled={isDefault || busy}
            onClick={() => setDraft(toDraft(answer.defaults))}
            className={`h-[34px] cursor-pointer rounded-[8px] border px-3.5 text-[12.5px] font-semibold disabled:cursor-default disabled:opacity-50 ${button}`}
          >
            Use the defaults
          </button>
          <button
            type="submit"
            disabled={!valid || !changed || busy}
            className="h-[34px] cursor-pointer rounded-[8px] bg-[#2563EB] px-4 text-[12.5px] font-semibold text-white hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-60"
          >
            {busy ? 'Saving…' : 'Save'}
          </button>
        </div>
      </form>
    </section>
  );
}
