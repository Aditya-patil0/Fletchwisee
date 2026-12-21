import React, { useEffect, useState } from 'react';
import { ExternalLink, Loader2 } from 'lucide-react';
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
  type SavedKey,
} from '../api/admin';
import { errorMessage } from '../api/client';
import { getAdminStyles, type Theme } from '../lib/theme';
import { formatTimeAgo } from '../lib/timeAgo';
import { Switch, TextField } from './AdminControls';

interface AdminJobApisProps {
  theme: Theme;
  onNotify: (message: string) => void;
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

const count = (value: number, word: string, plural = `${word}s`) =>
  `${value.toLocaleString('en-IN')} ${value === 1 ? word : plural}`;

/** The number a field holds, or null when it is not a whole number in the range. */
function parseIn(value: string, { min, max }: NumberRange): number | null {
  const number = /^\d+$/.test(value.trim()) ? Number(value.trim()) : null;
  return number !== null && number >= min && number <= max ? number : null;
}

const rangeError = ({ min, max }: NumberRange) => `Enter a whole number from ${min} to ${max}.`;

/** Where jobs come from: every API with its keys and switch, and what they search for. */
export function AdminJobApis({ theme, onNotify }: AdminJobApisProps) {
  const { mutedText } = getAdminStyles(theme);
  const [answer, setAnswer] = useState<JobSearchAnswer | null>(null);
  const [error, setError] = useState<string | null>(null);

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

  const cards = (apis: JobApi[], { ranges, runsPerDay }: JobSearchAnswer) =>
    apis.map((api) => (
      <ApiCard
        key={api.code}
        theme={theme}
        api={api}
        ranges={ranges}
        runsPerDay={runsPerDay}
        onSaved={setAnswer}
        onCounted={(calls) => countCalls(api.code, calls)}
        onNotify={onNotify}
      />
    ));

  return (
    <section aria-labelledby="job-apis-title">
      <h2 id="job-apis-title" className="text-[16px] font-extrabold tracking-[-0.02em]">
        Job search APIs
      </h2>
      <p className={`mt-1 max-w-[760px] text-[12.5px] ${mutedText}`}>
        Where the jobs come from. Every fetch run asks each API that is on and has a key. A job is
        kept when its title matches a role of the Catalog. Changes apply from the next fetch run.
      </p>
      {error && (
        <p role="alert" className="mt-3 text-[13px] text-[#E11D48]">
          {error}
        </p>
      )}
      {!answer && !error && (
        <div role="status" className={`mt-3 flex items-center gap-2 text-[13px] ${mutedText}`}>
          <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" /> Loading job APIs…
        </div>
      )}
      {answer && (
        <>
          <div className="mt-4 grid items-start gap-4 lg:grid-cols-2">
            {cards(answer.apis.filter((api) => api.apiKey), answer)}
          </div>
          <SearchForm theme={theme} answer={answer} onSaved={setAnswer} onNotify={onNotify} />
          <h2 className="mt-6 text-[16px] font-extrabold tracking-[-0.02em]">Job boards</h2>
          <p className={`mt-1 max-w-[760px] text-[12.5px] ${mutedText}`}>
            The companies&apos; own boards, which need no key. A company gets its board in the Catalog,
            or by itself when a job an API found links to one.
          </p>
          <div className="mt-4 grid items-start gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {cards(answer.apis.filter((api) => !api.apiKey), answer)}
          </div>
        </>
      )}
    </section>
  );
}

/** "Saved, ends in ab12" for the empty field of a key. The key itself never comes back from the API. */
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
  onSaved: (answer: JobSearchAnswer) => void;
  onCounted: (callsThisMonth: number) => void;
  onNotify: (message: string) => void;
}

const limitText = (limit: number | null) => (limit === null ? '' : String(limit));

function ApiCard({ theme, api, ranges, runsPerDay, onSaved, onCounted, onNotify }: ApiCardProps) {
  const { panel, mutedText, button, divider } = getAdminStyles(theme);
  const about = ABOUT[api.code];
  const [appId, setAppId] = useState('');
  const [apiKey, setApiKey] = useState('');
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
  const changed =
    appId.trim() !== '' ||
    apiKey.trim() !== '' ||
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
      onSaved(await saveJobApi(api.code, changes));
      setAppId('');
      setApiKey('');
      onNotify(message);
    });

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    if (callsPerRun === null || monthlyLimit === null || !changed) return;
    void save(
      {
        callsPerRun,
        monthlyLimit,
        appId: appId.trim() || undefined,
        apiKey: apiKey.trim() || undefined,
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

  return (
    <article aria-label={api.name} className={`min-w-0 rounded-[14px] border p-4 ${panel}`}>
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <h3 className="text-[14px] font-bold">{api.name}</h3>
          <p className={`mt-0.5 text-[12px] ${mutedText}`}>{about.text}</p>
        </div>
        <Switch
          theme={theme}
          label={`Use ${api.name}`}
          checked={api.isEnabled}
          onChange={(isEnabled) =>
            void save({ isEnabled }, `${api.name} is ${isEnabled ? 'on' : 'off'}.`)
          }
        />
      </div>

      {api.apiKey && (
        <form onSubmit={submit} noValidate autoComplete="off" className="mt-3 space-y-3">
          <div className={`grid gap-3 ${api.appId ? 'sm:grid-cols-2' : ''}`}>
            {api.appId && (
              <TextField
                theme={theme}
                label={about.idLabel ?? 'App id'}
                value={appId}
                onChange={setAppId}
                placeholder={
                  about.idDefault && !api.appId.isSet
                    ? `Not set, uses ${about.idDefault}`
                    : savedText(api.appId)
                }
              />
            )}
            <TextField
              theme={theme}
              type="password"
              label={about.keyLabel ?? 'Key'}
              value={apiKey}
              onChange={setApiKey}
              placeholder={savedText(api.apiKey)}
            />
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <TextField
              theme={theme}
              label="Searches per run"
              value={calls}
              onChange={setCalls}
              hint={
                callsPerRun === null
                  ? undefined
                  : `${count(callsPerRun * runsPerDay, 'search', 'searches')} a day (${runsPerDay} runs). All ${api.searchCount} searches take ${count(Math.ceil(api.searchCount / callsPerRun), 'run')}.`
              }
              error={callsPerRun === null ? rangeError(ranges.callsPerRun) : undefined}
            />
            <TextField
              theme={theme}
              label="Monthly limit"
              value={limit}
              onChange={setLimit}
              placeholder="No limit"
              hint="The searches your account allows in a month. Empty for no limit."
              error={monthlyLimit === null ? rangeError(ranges.monthlyLimit) : undefined}
            />
          </div>
          <p className={`text-[12px] ${mutedText}`}>
            <span className="font-semibold">
              {api.monthlyLimit === null
                ? `${api.callsThisMonth.toLocaleString('en-IN')} this month, no limit`
                : `${api.callsThisMonth.toLocaleString('en-IN')} of ${api.monthlyLimit.toLocaleString('en-IN')} this month`}
            </span>
            {callsPerRun !== null &&
              ` · Estimate: ${callsPerRun} × ${runsPerDay} runs × ${DAYS_A_MONTH} days = ${estimate.toLocaleString('en-IN')} a month`}
          </p>
          {isOverLimit && (
            <p role="note" className="text-[12px] font-medium text-[#D97706]">
              The estimate is over the monthly limit. The API stops for the rest of the month when the
              limit is reached.
            </p>
          )}
          <div className="flex flex-wrap items-center justify-end gap-2">
            {about.site && (
              <a
                href={about.site}
                target="_blank"
                rel="noopener noreferrer"
                className="mr-auto inline-flex items-center gap-1 text-[12px] font-semibold text-[#3B82F6] hover:underline"
              >
                Get a key <ExternalLink className="h-3 w-3" aria-hidden="true" />
              </a>
            )}
            {(api.apiKey.isSet || api.appId?.isSet) && (
              <button
                type="button"
                disabled={busy !== null}
                aria-label={`Remove the keys of ${api.name}`}
                onClick={() =>
                  void save(
                    { apiKey: '', ...(api.appId ? { appId: '' } : {}) },
                    `The keys of ${api.name} are removed.`
                  )
                }
                className="h-[34px] cursor-pointer rounded-[8px] px-2 text-[12.5px] font-semibold text-[#F87171] hover:bg-[#EF4444]/10 disabled:opacity-60"
              >
                Remove keys
              </button>
            )}
            <button
              type="button"
              disabled={isDefault || busy !== null}
              aria-label={`Use the defaults of ${api.name}`}
              onClick={() => {
                setCalls(String(api.defaultCallsPerRun));
                setLimit(limitText(api.defaultMonthlyLimit));
              }}
              className={`h-[34px] cursor-pointer rounded-[8px] border px-3.5 text-[12.5px] font-semibold disabled:cursor-default disabled:opacity-50 ${button}`}
            >
              Use the defaults
            </button>
            <button
              type="button"
              disabled={!hasKeys || changed || busy !== null}
              aria-label={`Test ${api.name}`}
              onClick={() => void test()}
              className={`h-[34px] cursor-pointer rounded-[8px] border px-3.5 text-[12.5px] font-semibold disabled:cursor-default disabled:opacity-50 ${button}`}
            >
              {busy === 'test' ? 'Testing…' : 'Test'}
            </button>
            <button
              type="submit"
              disabled={!changed || callsPerRun === null || monthlyLimit === null || busy !== null}
              aria-label={`Save ${api.name}`}
              className="h-[34px] cursor-pointer rounded-[8px] bg-[#2563EB] px-4 text-[12.5px] font-semibold text-white hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-60"
            >
              {busy === 'save' ? 'Saving…' : 'Save'}
            </button>
          </div>
        </form>
      )}

      {error && (
        <p role="alert" className="mt-3 text-[12.5px] break-words text-[#E11D48]">
          {error}
        </p>
      )}
      {testResult && (
        <p role="status" className="mt-3 text-[12.5px] font-medium text-[#16A34A]">
          {testResult}
        </p>
      )}
      <div className={`mt-3 border-t pt-2.5 text-[12px] ${divider} ${mutedText}`}>
        <LastRun api={api} hasKeys={hasKeys} />
      </div>
    </article>
  );
}

/** What the last fetch run got from this API. The job boards have their own status in the Catalog. */
function LastRun({ api, hasKeys }: { api: JobApi; hasKeys: boolean }) {
  const open = `${count(api.openJobs, 'open job')} found here.`;
  if (!api.apiKey) return <p>{open}</p>;
  if (!hasKeys) return <p>No key yet, so it is not used. {open}</p>;
  if (!api.lastRunAt) return <p>Not used yet. The next fetch run starts it.</p>;
  const failed = api.lastStatus === 'failed';
  return (
    <>
      <p>
        Last run {formatTimeAgo(api.lastRunAt)}: {count(api.lastCalls, 'search', 'searches')},{' '}
        {count(api.lastJobs, 'job')} found, {api.lastNewJobs} new. {open}
      </p>
      {api.lastError && (
        <p className={`mt-1 break-words ${failed ? 'text-[#E11D48]' : 'text-[#D97706]'}`}>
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
    hint: 'One per line. What the APIs search for. Which jobs are kept is up to the roles.',
  },
  {
    key: 'countries',
    label: 'Countries (Adzuna)',
    hint: 'One per line, two letters, for example “in” for India.',
  },
  {
    key: 'locations',
    label: 'Locations (Google Jobs, JSearch, Bright Data)',
    hint: 'One per line, for example “India” or “Remote”.',
  },
];

const NUMBERS: { key: NumberKey; label: string; hint: string }[] = [
  {
    key: 'maxAgeDays',
    label: 'Jobs posted in the last (days)',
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

interface SearchFormProps {
  theme: Theme;
  answer: JobSearchAnswer;
  onSaved: (answer: JobSearchAnswer) => void;
  onNotify: (message: string) => void;
}

/** What the APIs are asked for. Every search word is searched in every country or location, a few in each run. */
function SearchForm({ theme, answer, onSaved, onNotify }: SearchFormProps) {
  const { panel, mutedText, button } = getAdminStyles(theme);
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
      className={`mt-4 rounded-[14px] border p-5 ${panel}`}
    >
      <h3 className="text-[14px] font-bold">What to search for</h3>
      <p className={`mt-0.5 mb-4 text-[12px] ${mutedText}`}>
        Every search word is searched in every country (Adzuna) or location (the other APIs). Each run
        does the next few of them, and then starts again.
      </p>
      <div className="grid gap-4 md:grid-cols-3">
        {LISTS.map(({ key, label, hint }) => (
          <TextField
            key={key}
            theme={theme}
            multiline
            label={label}
            value={draft[key]}
            onChange={(value) => setDraft({ ...draft, [key]: value })}
            hint={hint}
            error={errors[key]}
          />
        ))}
        {NUMBERS.map(({ key, label, hint }) => (
          <TextField
            key={key}
            theme={theme}
            label={label}
            value={draft[key]}
            onChange={(value) => setDraft({ ...draft, [key]: value })}
            hint={`${hint} Default ${defaults[key]}.`}
            error={errors[key]}
          />
        ))}
      </div>
      {error && (
        <p role="alert" className="mt-4 text-[12.5px] text-[#E11D48]">
          {error}
        </p>
      )}
      <div className="mt-5 flex flex-wrap justify-end gap-2">
        <button
          type="button"
          disabled={isSame(defaults) || busy}
          onClick={() => setDraft(toDraft(defaults))}
          className={`h-[34px] cursor-pointer rounded-[8px] border px-3.5 text-[12.5px] font-semibold disabled:cursor-default disabled:opacity-50 ${button}`}
        >
          Use the default search
        </button>
        <button
          type="submit"
          disabled={!valid || isSame(settings) || busy}
          className="h-[34px] cursor-pointer rounded-[8px] bg-[#2563EB] px-4 text-[12.5px] font-semibold text-white hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-60"
        >
          {busy ? 'Saving…' : 'Save search'}
        </button>
      </div>
    </form>
  );
}
