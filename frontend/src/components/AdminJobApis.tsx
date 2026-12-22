import React, { useEffect, useState } from 'react';
import { ExternalLink, Loader2, Plus, RotateCcw, Trash2, X } from 'lucide-react';
import {
  getJobSearch,
  saveJobApi,
  saveJobSearch,
  testJobApi,
  type JobApi,
  type JobApiCode,
  type JobSearchAnswer,
  type JobSearchValues,
  type NumberRange,
  type ReadableKey,
  type SavedKey,
} from '../api/admin';
import { errorMessage } from '../api/client';
import { getAdminStyles, type Theme } from '../lib/theme';
import { formatTimeAgo } from '../lib/timeAgo';
import { AdminKeyAccess } from './AdminKeyAccess';
import { Switch, TextField } from './AdminControls';

interface AdminJobApisProps {
  theme: Theme;
  onNotify: (message: string) => void;
  children?: React.ReactNode;
}

// What each source is, and where an admin gets a key for it.
const ABOUT: Record<
  JobApiCode,
  { text: string; keyLabel?: string; idLabel?: string; idDefault?: string; site?: string }
> = {
  adzuna: {
    text: 'Jobs of many sites, one list per country. Gives the start of each description.',
    keyLabel: 'App key',
    site: 'https://developer.adzuna.com/',
  },
  google_jobs: {
    text: 'Google Jobs, through SerpApi. About 10 jobs a search, with the full description.',
    keyLabel: 'SerpApi key',
    site: 'https://serpapi.com/',
  },
  jsearch: {
    text: 'Jobs of many sites, through RapidAPI. About 10 jobs a search.',
    keyLabel: 'RapidAPI key',
    site: 'https://rapidapi.com/',
  },
  bright_data: {
    text: 'Google Jobs, through Bright Data. About 10 jobs a search, with the full description.',
    keyLabel: 'Bright Data API key',
    idLabel: 'Zone (optional)',
    idDefault: 'serp_api1',
    site: 'https://brightdata.com/products/serp-api',
  },
  greenhouse: { text: 'boards.greenhouse.io' },
  lever: { text: 'jobs.lever.co' },
  ashby: { text: 'jobs.ashbyhq.com' },
  smartrecruiters: { text: 'jobs.smartrecruiters.com' },
  workday: { text: 'myworkdayjobs.com' },
};

const DAYS_A_MONTH = 30;
const HIDE_KEYS_AFTER_MS = 5 * 60_000;

const count = (value: number, word: string, plural = `${word}s`) =>
  `${value.toLocaleString('en-IN')} ${value === 1 ? word : plural}`;

/** The number a field holds, or null when it is not a whole number in the range. */
function parseIn(value: string, { min, max }: NumberRange): number | null {
  const number = /^\d+$/.test(value.trim()) ? Number(value.trim()) : null;
  return number !== null && number >= min && number <= max ? number : null;
}

const rangeError = ({ min, max }: NumberRange) => `Enter a whole number from ${min} to ${max}.`;

/** Where jobs come from: every API with its keys and switch, and what they search for. */
export function AdminJobApis({ theme, onNotify, children }: AdminJobApisProps) {
  const { panel, mutedText, divide, errorText } = getAdminStyles(theme);
  const [answer, setAnswer] = useState<JobSearchAnswer | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [shown, setShown] = useState<ReadableKey[] | null>(null);
  const areKeysShown = shown !== null;

  useEffect(() => {
    if (!areKeysShown) return;
    const timer = setTimeout(() => setShown(null), HIDE_KEYS_AFTER_MS);
    return () => clearTimeout(timer);
  }, [areKeysShown]);

  useEffect(() => {
    let ignore = false;
    getJobSearch().then(
      (loaded) => !ignore && setAnswer(loaded),
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, []);

  const countCalls = (code: JobApiCode, callsThisMonth: number) =>
    setAnswer(
      (prev) =>
        prev && {
          ...prev,
          apis: prev.apis.map((api) => (api.code === code ? { ...api, callsThisMonth } : api)),
        }
    );

  const handleSaved = (code: JobApiCode, saved: JobSearchAnswer, changes: KeyChanges) => {
    setAnswer(saved);
    setShown((prev) => {
      if (!prev) return prev;
      const old = prev.find((key) => key.code === code);
      const next = {
        code,
        appId: changes.appId === undefined ? (old?.appId ?? null) : changes.appId || null,
        apiKey: changes.apiKey === undefined ? (old?.apiKey ?? null) : changes.apiKey || null,
      };
      return [...prev.filter((key) => key.code !== code), next];
    });
  };

  const boards = answer?.apis.filter((api) => !api.apiKey) ?? [];

  return (
    <>
      <section aria-labelledby="job-apis-title">
        <div className="flex min-h-[32px] flex-wrap items-center justify-between gap-x-4 gap-y-2">
          <div className="flex min-w-0 flex-wrap items-baseline gap-x-2.5">
            <h1 className="mr-2 text-[20px] font-extrabold tracking-[-0.025em]">Settings</h1>
            <h2 id="job-apis-title" className="text-[14px] font-bold tracking-[-0.01em]">
              Job search APIs
            </h2>
            <p className={`text-[12px] ${mutedText}`}>Changes apply from the next fetch run.</p>
          </div>
          {answer && (
            <AdminKeyAccess
              theme={theme}
              shown={shown}
              describe={(key) => describeKey(answer, key)}
              onShow={setShown}
              onHide={() => setShown(null)}
              onNotify={onNotify}
            />
          )}
        </div>
        {error && (
          <p role="alert" className={`mt-3 text-[13px] ${errorText}`}>
            {error}
          </p>
        )}
        {!answer && !error && (
          <div role="status" className={`mt-3 flex items-center gap-2 text-[13px] ${mutedText}`}>
            <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" /> Loading job APIs…
          </div>
        )}
        {answer && (
          <div className="mt-2.5 grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
            {answer.apis
              .filter((api) => api.apiKey)
              .map((api) => (
                <ApiCard
                  key={api.code}
                  theme={theme}
                  api={api}
                  ranges={answer.ranges}
                  runsPerDay={answer.runsPerDay}
                  areKeysShown={areKeysShown}
                  shownKey={shown?.find((key) => key.code === api.code)}
                  onSaved={(saved, changes) => handleSaved(api.code, saved, changes)}
                  onCounted={(calls) => countCalls(api.code, calls)}
                  onNotify={onNotify}
                />
              ))}
          </div>
        )}
      </section>

      <div className="grid items-stretch gap-3 md:grid-cols-2 xl:grid-cols-4">
        {answer && (
          <SearchForm theme={theme} answer={answer} onSaved={setAnswer} onNotify={onNotify} />
        )}
        {answer && (
          <section
            aria-labelledby="job-boards-title"
            className={`min-w-0 rounded-[14px] border p-3.5 ${panel}`}
          >
            <h2 id="job-boards-title" className="text-[13.5px] font-bold">
              Job boards
            </h2>
            <p className={`mt-0.5 text-[11.5px] ${mutedText}`}>
              Read directly, without a key.
            </p>
            <div className={`mt-1.5 divide-y ${divide}`}>
              {boards.map((api) => (
                <BoardRow
                  key={api.code}
                  theme={theme}
                  api={api}
                  onSaved={setAnswer}
                  onNotify={onNotify}
                />
              ))}
            </div>
          </section>
        )}
        {children}
      </div>
    </>
  );
}

type KeyChanges = { appId?: string; apiKey?: string };

function describeKey(answer: JobSearchAnswer, key: ReadableKey): string {
  const { idLabel = 'App id', keyLabel = 'Key' } = ABOUT[key.code];
  return [
    answer.apis.find((api) => api.code === key.code)?.name ?? key.code,
    ...(key.appId ? [`${idLabel.replace(' (optional)', '')}: ${key.appId}`] : []),
    ...(key.apiKey ? [`${keyLabel}: ${key.apiKey}`] : []),
  ].join('\n');
}

/** "Saved, ends in ab12" for the empty field of a key. The key itself comes back only for an emailed code. */
function savedText(key: SavedKey): string {
  if (!key.isSet) return 'Not set';
  if (!key.isReadable) return 'Cannot be read, enter it again';
  return key.ending ? `Saved, ends in ${key.ending}` : 'Saved';
}

interface ApiCardProps {
  theme: Theme;
  api: JobApi;
  ranges: JobSearchAnswer['ranges'];
  runsPerDay: number;
  areKeysShown: boolean;
  shownKey?: ReadableKey;
  onSaved: (answer: JobSearchAnswer, changes: KeyChanges) => void;
  onCounted: (callsThisMonth: number) => void;
  onNotify: (message: string) => void;
}

const limitText = (limit: number | null) => (limit === null ? '' : String(limit));

function ApiCard({
  theme,
  api,
  ranges,
  runsPerDay,
  areKeysShown,
  shownKey,
  onSaved,
  onCounted,
  onNotify,
}: ApiCardProps) {
  const { panel, mutedText, button, divider, errorText } = getAdminStyles(theme);
  const isLight = theme === 'light';
  const about = ABOUT[api.code];
  const shownAppId = shownKey?.appId ?? '';
  const shownApiKey = shownKey?.apiKey ?? '';
  const [typedAppId, setAppId] = useState<string | null>(null);
  const [typedApiKey, setApiKey] = useState<string | null>(null);
  const appId = typedAppId ?? shownAppId;
  const apiKey = typedApiKey ?? shownApiKey;
  const [calls, setCalls] = useState(String(api.callsPerRun));
  const [limit, setLimit] = useState(limitText(api.monthlyLimit));
  const [busy, setBusy] = useState<'save' | 'test' | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [testResult, setTestResult] = useState<string | null>(null);

  const callsPerRun = parseIn(calls, ranges.callsPerRun);
  const monthlyLimit = limit.trim() === '' ? 0 : parseIn(limit, ranges.monthlyLimit);
  const estimate = (callsPerRun ?? 0) * runsPerDay * DAYS_A_MONTH;
  const isOverLimit = !!monthlyLimit && estimate > monthlyLimit;
  const isDefault =
    callsPerRun === api.defaultCallsPerRun && monthlyLimit === (api.defaultMonthlyLimit ?? 0);
  const hasKeys = !!api.apiKey?.isSet && (!api.needsAppId || !!api.appId?.isSet);
  const newAppId = appId.trim() === shownAppId ? undefined : appId.trim() || undefined;
  const newApiKey = apiKey.trim() === shownApiKey ? undefined : apiKey.trim() || undefined;
  const changed =
    newAppId !== undefined ||
    newApiKey !== undefined ||
    callsPerRun !== api.callsPerRun ||
    monthlyLimit !== (api.monthlyLimit ?? 0);

  /** Runs one request, and shows its error in the card. */
  const run = async (kind: NonNullable<typeof busy>, request: () => Promise<void>) => {
    if (busy) return;
    setBusy(kind);
    setError(null);
    setTestResult(null);
    try {
      await request();
    } catch (reason) {
      setError(errorMessage(reason));
    }
    setBusy(null);
  };

  const save = (changes: Parameters<typeof saveJobApi>[1], message: string) =>
    run('save', async () => {
      onSaved(await saveJobApi(api.code, changes), changes);
      setAppId(null);
      setApiKey(null);
      onNotify(message);
    });

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    if (callsPerRun === null || monthlyLimit === null || !changed) return;
    void save(
      {
        callsPerRun,
        monthlyLimit,
        appId: newAppId,
        apiKey: newApiKey,
      },
      `${api.name} is saved.`
    );
  };

  const test = () =>
    run('test', async () => {
      const result = await testJobApi(api.code);
      onCounted(result.callsThisMonth);
      if (result.works)
        setTestResult(
          `It works: ${count(result.jobs, 'job')} for “${result.search}”, ${result.matching} of them match a role.`
        );
      else setError(result.error ?? 'It does not work.');
    });

  const used = api.monthlyLimit ? Math.min(100, (api.callsThisMonth / api.monthlyLimit) * 100) : 0;
  const iconButton = `flex h-[30px] w-[30px] shrink-0 cursor-pointer items-center justify-center rounded-[8px] border disabled:cursor-default disabled:opacity-40 ${button}`;

  return (
    <article
      aria-label={api.name}
      className={`flex min-w-0 flex-col rounded-[14px] border p-3.5 ${panel}`}
    >
      <div className="flex items-center justify-between gap-2">
        <h3 title={about.text} className="min-w-0 truncate text-[13.5px] font-bold">
          {api.name}
        </h3>
        <div className="flex shrink-0 items-center gap-2.5">
          {about.site && (
            <a
              href={about.site}
              target="_blank"
              rel="noopener noreferrer"
              aria-label={`Get a key for ${api.name}`}
              className="inline-flex items-center gap-1 text-[11.5px] font-semibold text-[#3B82F6] hover:underline"
            >
              Get a key <ExternalLink className="h-3 w-3" aria-hidden="true" />
            </a>
          )}
          <Switch
            theme={theme}
            label={`Use ${api.name}`}
            checked={api.isEnabled}
            onChange={(isEnabled) =>
              void save({ isEnabled }, `${api.name} is ${isEnabled ? 'on' : 'off'}.`)
            }
          />
        </div>
      </div>

      <form
        onSubmit={submit}
        noValidate
        autoComplete="off"
        className="mt-2.5 flex flex-1 flex-col gap-2.5"
      >
        <div className={`grid gap-2 ${api.appId ? 'grid-cols-[2fr_3fr]' : ''}`}>
          {api.appId && (
            <TextField
              theme={theme}
              compact
              label={about.idLabel ?? 'App id'}
              value={appId}
              onChange={setAppId}
              title={appId || (about.idDefault && `Without a zone ${about.idDefault} is used`)}
              placeholder={
                about.idDefault && !api.appId.isSet ? about.idDefault : savedText(api.appId)
              }
            />
          )}
          {api.apiKey && (
            <TextField
              theme={theme}
              compact
              type={areKeysShown ? 'text' : 'password'}
              label={about.keyLabel ?? 'Key'}
              value={apiKey}
              onChange={setApiKey}
              title={areKeysShown ? apiKey || undefined : undefined}
              placeholder={savedText(api.apiKey)}
            />
          )}
        </div>
        <div className="grid grid-cols-2 gap-2">
          <TextField
            theme={theme}
            compact
            label="Searches per run"
            value={calls}
            onChange={setCalls}
            title={
              callsPerRun === null
                ? undefined
                : `${count(callsPerRun * runsPerDay, 'search', 'searches')} a day (${runsPerDay} runs). All ${api.searchCount} searches take ${count(Math.ceil(api.searchCount / callsPerRun), 'run')}.`
            }
            error={callsPerRun === null ? rangeError(ranges.callsPerRun) : undefined}
          />
          <TextField
            theme={theme}
            compact
            label="Monthly limit"
            value={limit}
            onChange={setLimit}
            placeholder="No limit"
            title="The searches your account allows in a month. Empty for no limit."
            error={monthlyLimit === null ? rangeError(ranges.monthlyLimit) : undefined}
          />
        </div>
        <div className={`text-[11.5px] ${mutedText}`}>
          <div
            aria-hidden="true"
            className={`mb-1.5 h-1 overflow-hidden rounded-full ${isLight ? 'bg-[#E7E2FA]' : 'bg-white/10'}`}
          >
            <div
              className={`h-full rounded-full ${used >= 90 ? 'bg-[#D97706]' : 'bg-[#3B82F6]'}`}
              style={{ width: `${used}%` }}
            />
          </div>
          <div className="flex flex-wrap justify-between gap-x-2">
            <span className="font-semibold">
              {api.monthlyLimit === null
                ? `${api.callsThisMonth.toLocaleString('en-IN')} this month, no limit`
                : `${api.callsThisMonth.toLocaleString('en-IN')} of ${api.monthlyLimit.toLocaleString('en-IN')} this month`}
            </span>
            {callsPerRun !== null && (
              <span title={`${callsPerRun} × ${runsPerDay} runs × ${DAYS_A_MONTH} days`}>
                Estimate {estimate.toLocaleString('en-IN')}
              </span>
            )}
          </div>
          {isOverLimit && (
            <p role="note" className="mt-1 font-medium text-[#D97706]">
              Over the monthly limit: it will stop before the month ends.
            </p>
          )}
        </div>
        {error && (
          <p role="alert" className={`text-[12px] break-words ${errorText}`}>
            {error}
          </p>
        )}
        {testResult && (
          <p role="status" className="text-[12px] font-medium text-[#16A34A]">
            {testResult}
          </p>
        )}
        <div className="mt-auto flex items-center gap-1.5">
          <button
            type="submit"
            disabled={!changed || callsPerRun === null || monthlyLimit === null || busy !== null}
            aria-label={`Save ${api.name}`}
            className="h-[30px] flex-1 cursor-pointer rounded-[8px] bg-[#2563EB] px-2 text-[12px] font-semibold text-white hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-60"
          >
            {busy === 'save' ? 'Saving…' : 'Save'}
          </button>
          <button
            type="button"
            disabled={!hasKeys || changed || busy !== null}
            aria-label={`Test ${api.name}`}
            onClick={() => void test()}
            className={`h-[30px] flex-1 cursor-pointer rounded-[8px] border px-2 text-[12px] font-semibold disabled:cursor-default disabled:opacity-50 ${button}`}
          >
            {busy === 'test' ? 'Testing…' : 'Test'}
          </button>
          <button
            type="button"
            disabled={isDefault || busy !== null}
            aria-label={`Use the defaults of ${api.name}`}
            title="Use the defaults"
            onClick={() => {
              setCalls(String(api.defaultCallsPerRun));
              setLimit(limitText(api.defaultMonthlyLimit));
            }}
            className={iconButton}
          >
            <RotateCcw aria-hidden="true" className="h-3.5 w-3.5" />
          </button>
          {(api.apiKey?.isSet || api.appId?.isSet) && (
            <button
              type="button"
              disabled={busy !== null}
              aria-label={`Remove the keys of ${api.name}`}
              title="Remove the keys"
              onClick={() =>
                void save(
                  { apiKey: '', ...(api.appId ? { appId: '' } : {}) },
                  `The keys of ${api.name} are removed.`
                )
              }
              className={`${iconButton} text-[#F87171]`}
            >
              <Trash2 aria-hidden="true" className="h-3.5 w-3.5" />
            </button>
          )}
        </div>
      </form>

      <div className={`mt-2.5 border-t pt-2 text-[11.5px] leading-snug ${divider} ${mutedText}`}>
        <LastRun theme={theme} api={api} hasKeys={hasKeys} />
      </div>
    </article>
  );
}

interface BoardRowProps {
  theme: Theme;
  api: JobApi;
  onSaved: (answer: JobSearchAnswer) => void;
  onNotify: (message: string) => void;
}

function BoardRow({ theme, api, onSaved, onNotify }: BoardRowProps) {
  const { mutedText, errorText } = getAdminStyles(theme);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const change = async (isEnabled: boolean) => {
    if (busy) return;
    setBusy(true);
    setError(null);
    try {
      onSaved(await saveJobApi(api.code, { isEnabled }));
      onNotify(`${api.name} is ${isEnabled ? 'on' : 'off'}.`);
    } catch (reason) {
      setError(errorMessage(reason));
    }
    setBusy(false);
  };

  return (
    <article aria-label={api.name} className="py-2">
      <div className="flex items-center justify-between gap-3">
        <h3 title={ABOUT[api.code].text} className="min-w-0 truncate text-[12.5px] font-semibold">
          {api.name}
        </h3>
        <div className="flex shrink-0 items-center gap-2.5">
          <span className={`text-[11.5px] tabular-nums ${mutedText}`}>
            {count(api.openJobs, 'open job')}
          </span>
          <Switch
            theme={theme}
            label={`Use ${api.name}`}
            checked={api.isEnabled}
            onChange={(isEnabled) => void change(isEnabled)}
          />
        </div>
      </div>
      {error && (
        <p role="alert" className={`mt-1 text-[12px] ${errorText}`}>
          {error}
        </p>
      )}
    </article>
  );
}

/** What the last fetch run got from this API. */
function LastRun({ theme, api, hasKeys }: { theme: Theme; api: JobApi; hasKeys: boolean }) {
  const { errorText } = getAdminStyles(theme);
  if (!hasKeys) return <p>No key yet, so it is not used.</p>;
  if (!api.lastRunAt) return <p>Not used yet. The next fetch run starts it.</p>;
  const failed = api.lastStatus === 'failed';
  return (
    <>
      <p title={`${count(api.lastCalls, 'search', 'searches')}. ${count(api.openJobs, 'open job')} found here.`}>
        {formatTimeAgo(api.lastRunAt)}: {count(api.lastJobs, 'job')} found, {api.lastNewJobs} new
      </p>
      {api.lastError && (
        <p className={`mt-1 break-words ${failed ? errorText : 'text-[#D97706]'}`}>
          {failed && api.consecutiveFailures > 1 && `Failed ${api.consecutiveFailures} times in a row. `}
          {api.lastError}
        </p>
      )}
    </>
  );
}

type ListKey = 'searchTerms' | 'countries' | 'locations';
type NumberKey = 'maxAgeDays' | 'resultsPerPage' | 'keepDays';

const LISTS: { key: ListKey; label: string; hint: string }[] = [
  {
    key: 'searchTerms',
    label: 'Search words',
    hint: 'What the APIs search for. Which jobs are kept is up to the roles.',
  },
  {
    key: 'countries',
    label: 'Countries (Adzuna)',
    hint: 'Two letters, for example “in” for India.',
  },
  {
    key: 'locations',
    label: 'Locations (the others)',
    hint: 'For Google Jobs, JSearch and Bright Data, for example “India” or “Remote”.',
  },
];

const NUMBERS: { key: NumberKey; label: string; hint: string }[] = [
  {
    key: 'maxAgeDays',
    label: 'Posted in the last (days)',
    hint: 'Older jobs are not asked for, and never emailed as new.',
  },
  { key: 'resultsPerPage', label: 'Jobs per search (Adzuna)', hint: 'The others decide this themselves.' },
  {
    key: 'keepDays',
    label: 'Close a job after (days)',
    hint: 'When no search found it again for this long.',
  },
];

type SearchDraft = Record<ListKey | NumberKey, string>;

const toDraft = (values: JobSearchValues): SearchDraft => ({
  searchTerms: values.searchTerms.join('\n'),
  countries: values.countries.join('\n'),
  locations: values.locations.join('\n'),
  maxAgeDays: String(values.maxAgeDays),
  resultsPerPage: String(values.resultsPerPage),
  keepDays: String(values.keepDays),
});

const toList = (text: string) =>
  text
    .split(/[\n,]/)
    .map((line) => line.trim())
    .filter(Boolean);

/** A list edited as tags: each entry is a chip with a remove button, and a box adds new ones (Enter or comma). */
function TagField({
  theme,
  label,
  hint,
  values,
  error,
  onChange,
}: {
  theme: Theme;
  label: string;
  hint: string;
  values: string[];
  error?: string;
  onChange: (values: string[]) => void;
}) {
  const { input, mutedText, errorText } = getAdminStyles(theme);
  const [text, setText] = useState('');
  const isLight = theme === 'light';
  const add = () => {
    const added = toList(text).filter((entry) => !values.includes(entry));
    if (added.length > 0) onChange([...values, ...added]);
    setText('');
  };
  return (
    <div role="group" aria-label={label} className="flex min-w-0 flex-col gap-1.5">
      <span className="text-[12px] font-semibold">{label}</span>
      <div
        className={`flex min-h-[40px] flex-wrap items-center gap-1.5 rounded-[10px] border p-1.5 ${
          error ? 'border-[#F87171]' : isLight ? 'border-[#DCD6F5] bg-white' : 'border-white/[0.12] bg-[#160D28]'
        }`}
      >
        {values.map((value) => (
          <span
            key={value}
            className={`inline-flex items-center gap-1 rounded-full py-[3px] pr-1 pl-2.5 text-[12px] font-semibold ${
              isLight ? 'bg-[#F1ECFF] text-[#3B2A7A]' : 'bg-[#7C5CFF]/[0.2] text-[#EDE9FE]'
            }`}
          >
            {value}
            <button
              type="button"
              aria-label={`Remove ${value}`}
              onClick={() => onChange(values.filter((entry) => entry !== value))}
              className="flex h-4 w-4 cursor-pointer items-center justify-center rounded-full hover:bg-black/20"
            >
              <X aria-hidden="true" className="h-3 w-3" />
            </button>
          </span>
        ))}
        <span className="flex min-w-[120px] flex-1 items-center gap-1">
          <input
            aria-label={`Add to ${label}`}
            value={text}
            placeholder="Add…"
            onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter' || e.key === ',') {
                e.preventDefault();
                add();
              }
            }}
            onBlur={add}
            className={`h-7 min-w-0 flex-1 bg-transparent px-1.5 text-[12.5px] focus:outline-none ${input} border-0`}
          />
          {text.trim() && (
            <button type="button" aria-label={`Add ${text.trim()}`} onClick={add} className="cursor-pointer p-1">
              <Plus aria-hidden="true" className="h-3.5 w-3.5" />
            </button>
          )}
        </span>
      </div>
      <span className={`text-[11px] ${error ? errorText : mutedText}`}>{error ?? hint}</span>
    </div>
  );
}

interface SearchFormProps {
  theme: Theme;
  answer: JobSearchAnswer;
  onSaved: (answer: JobSearchAnswer) => void;
  onNotify: (message: string) => void;
}

/** What the APIs are asked for. Every search word is searched in every country or location, a few in each run. */
function SearchForm({ theme, answer, onSaved, onNotify }: SearchFormProps) {
  const { panel, mutedText, button, errorText } = getAdminStyles(theme);
  const { settings, defaults, ranges } = answer;
  const [draft, setDraft] = useState<SearchDraft>(() => toDraft(settings));
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const errors: Partial<Record<ListKey | NumberKey, string>> = {};
  for (const { key } of NUMBERS)
    if (parseIn(draft[key], ranges[key]) === null) errors[key] = rangeError(ranges[key]);
  const { searchTerms, locations } = ranges;
  const terms = toList(draft.searchTerms).length;
  const places = toList(draft.locations).length;
  if (terms < searchTerms.min || terms > searchTerms.max)
    errors.searchTerms = `Enter ${searchTerms.min} to ${searchTerms.max} search words.`;
  if (places < locations.min || places > locations.max)
    errors.locations = `Enter ${locations.min} to ${locations.max} locations.`;
  const countries = toList(draft.countries).map((code) => code.toLowerCase());
  const unknown = countries.filter((code) => !ranges.countries.includes(code));
  if (countries.length === 0) errors.countries = 'Enter at least one country.';
  else if (unknown.length > 0)
    errors.countries = `Adzuna has no jobs for: ${unknown.join(', ')}. It knows ${ranges.countries.join(', ')}.`;

  const isSame = (values: JobSearchValues) => {
    const other = toDraft(values);
    return (Object.keys(other) as (keyof SearchDraft)[]).every(
      (key) => toList(draft[key]).join('\n') === other[key]
    );
  };
  const valid = Object.keys(errors).length === 0;

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!valid || busy) return;
    setBusy(true);
    setError(null);
    try {
      const saved = await saveJobSearch({
        searchTerms: toList(draft.searchTerms),
        countries,
        locations: toList(draft.locations),
        maxAgeDays: Number(draft.maxAgeDays),
        resultsPerPage: Number(draft.resultsPerPage),
        keepDays: Number(draft.keepDays),
      });
      onSaved(saved);
      setDraft(toDraft(saved.settings));
      onNotify('The job search is saved.');
    } catch (reason) {
      setError(errorMessage(reason));
    }
    setBusy(false);
  };

  return (
    <form
      onSubmit={submit}
      noValidate
      aria-label="What to search for"
      className={`flex min-w-0 flex-col rounded-[14px] border p-3.5 md:col-span-2 ${panel}`}
    >
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <h2 className="text-[13.5px] font-bold">What to search for</h2>
        <p className={`text-[11.5px] tabular-nums ${mutedText}`}>
          {terms} words × {countries.length} countries = {terms * countries.length} searches · {terms} × {places} places ={' '}
          {terms * places}
        </p>
      </div>
      <p className={`mt-0.5 mb-3 text-[11.5px] ${mutedText}`}>
        Every search word in every country or place. Each run does the next few.
      </p>
      <div className="grid gap-x-4 gap-y-3 lg:grid-cols-2">
        <TagField
          theme={theme}
          label={LISTS[0].label}
          hint={LISTS[0].hint}
          values={toList(draft.searchTerms)}
          error={errors.searchTerms}
          onChange={(values) => setDraft({ ...draft, searchTerms: values.join('\n') })}
        />
        <TagField
          theme={theme}
          label={LISTS[2].label}
          hint={LISTS[2].hint}
          values={toList(draft.locations)}
          error={errors.locations}
          onChange={(values) => setDraft({ ...draft, locations: values.join('\n') })}
        />
        <div role="group" aria-label={LISTS[1].label} className="flex flex-col gap-1.5 lg:col-span-2">
          <span className="text-[12px] font-semibold">{LISTS[1].label}</span>
          <div className="flex flex-wrap gap-1.5">
            {ranges.countries.map((code) => {
              const on = countries.includes(code);
              return (
                <button
                  key={code}
                  type="button"
                  aria-pressed={on}
                  onClick={() =>
                    setDraft({
                      ...draft,
                      countries: (on ? countries.filter((c) => c !== code) : [...countries, code]).join('\n'),
                    })
                  }
                  className={`h-7 min-w-[40px] cursor-pointer rounded-[8px] border px-2 text-[12px] font-bold uppercase ${
                    on ? 'border-[#8B5CF6] bg-[#7C5CFF]/[0.2]' : button
                  }`}
                >
                  {code}
                </button>
              );
            })}
          </div>
          <span className={`text-[11px] ${errors.countries ? errorText : mutedText}`}>
            {errors.countries ?? 'Click a country to search it or not.'}
          </span>
        </div>
      </div>
      <div className="mt-3 grid gap-x-3 gap-y-2.5 sm:grid-cols-3">
        {NUMBERS.map(({ key, label, hint }) => (
          <TextField
            key={key}
            theme={theme}
            compact
            label={label}
            value={draft[key]}
            onChange={(value) => setDraft({ ...draft, [key]: value })}
            title={`${hint} Default ${defaults[key]}.`}
            error={errors[key]}
          />
        ))}
      </div>
      {error && (
        <p role="alert" className={`mt-2.5 text-[12px] ${errorText}`}>
          {error}
        </p>
      )}
      <div className="mt-auto flex flex-wrap justify-end gap-2 pt-3">
        <button
          type="button"
          disabled={isSame(defaults) || busy}
          onClick={() => setDraft(toDraft(defaults))}
          className={`h-[30px] cursor-pointer rounded-[8px] border px-3 text-[12px] font-semibold disabled:cursor-default disabled:opacity-50 ${button}`}
        >
          Use the default search
        </button>
        <button
          type="submit"
          disabled={!valid || isSame(settings) || busy}
          className="h-[30px] cursor-pointer rounded-[8px] bg-[#7C5CFF] px-3.5 text-[12px] font-semibold text-white hover:bg-[#6D4AF0] disabled:cursor-default disabled:opacity-60"
        >
          {busy ? 'Saving…' : 'Save search'}
        </button>
      </div>
    </form>
  );
}
