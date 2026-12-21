# Job sources

Where the jobs come from, how to set each source up, and what it costs. How the fetch worker uses them is in [workers.md](workers.md#job-search-apis); the tables are in [schema.md](schema.md#23-job_apis).

Admins enter the keys in the app under **Admin > Settings > Job search APIs** (`/admin/settings`). They are encrypted in the database. Never put a key in `.env`, `appsettings*.json`, a script, a test, a screenshot or a chat.

## The sources

| Source | Where to get the key | Field under Admin > Settings | Monthly limit | Searches per run | Jobs per search |
|---|---|---|---|---|---|
| **Adzuna** | [developer.adzuna.com](https://developer.adzuna.com): sign up, then the dashboard shows the application id and key | Adzuna: "App id" and "App key" | 2,500 | 25 | up to 50 |
| **Google Jobs (SerpApi)** | [serpapi.com/manage-api-key](https://serpapi.com/manage-api-key) | Google Jobs: "SerpApi key" | 250 (free plan) | 2 | about 10 |
| **JSearch (RapidAPI)**, endpoint `/search-v2` | [rapidapi.com](https://rapidapi.com): search for JSearch, subscribe to its free plan, then copy `x-rapidapi-key` from the code example of "Job Search" | JSearch: "RapidAPI key" | 100 | 1 | about 10 |
| **Bright Data** (SERP API, `brd_json=1`) | [brightdata.com](https://brightdata.com/products/serp-api): add a SERP API zone, then Account settings > Add API key | Bright Data: "Bright Data API key", and "Zone (optional)" when the zone is not called `serp_api1` | 5,000 | 55 | about 10 |
| **Greenhouse** | no key. Companies are under Admin > Catalog | only its switch, under "Job boards" | none | every active company, one call each | all open jobs of the company |

Lever, Ashby, SmartRecruiters and Workday work like Greenhouse: no key, one switch each, companies in the Catalog. See [Job boards](workers.md#job-boards).

The monthly limits are the first values of the app. Check in your account what your plan allows, and change the number on the card if it differs. Read the provider's terms before going live; a free key may be meant for trying out only.

**Starting a source:** enter the key, press **Save**, then **Test**. Test makes one real search, says how many jobs came back and how many fit a role, and stores nothing. The jobs come with the next fetch.

## Searches a month

Three fetches a day, 30 days:

| Source | Per run | A day | A month | Of the limit |
|---|---|---|---|---|
| Adzuna | 25 | 75 | 2,250 | 2,500 |
| Google Jobs (SerpApi) | 2 | 6 | 180 | 250 |
| JSearch | 1 | 3 | 90 | 100 |
| Bright Data | 55 | 165 | 4,950 | 5,000 |

- **Also counted:** every press of Test and every retry after an error.
- **A month of 31 days** needs 5,115 searches from Bright Data, more than its limit, so it can stop on the last day. Set 53 searches per run to stay below it.
- **The card** shows "X of Y this month" and this estimate, and warns when the estimate is over the limit.

## When a monthly limit is reached

- The source is skipped until the next calendar month (UTC), or until an admin raises the limit.
- Its card shows "Monthly limit reached" under the last run.
- The other sources go on, the fetch does not count as failed, and nobody is emailed about it.
- Test is refused too.

## When the jobs are fetched

Every day at **06:00, 12:00 and 17:00, India time (Asia/Kolkata)**. Set in `Fetch:SlotTimes` and `Fetch:TimeZone` in `backend/src/JobAlert.Api/appsettings.json`.

- The backend must be running. If it starts late, it still runs the slot up to 2 hours after its time.
- A failed fetch is tried again after 15 minutes, at most 3 times for each slot.
- One fetch reads the job boards first, then Adzuna, JSearch, Bright Data and Google Jobs.
- A key saved after a fetch is used by the next one.

**Now, by hand.** An admin can start a slot whose time has passed today and that has not worked today. On a failed run: Admin > Health, open the run, "Run the … fetch again". For a slot that never ran there is no button; use the browser console while signed in as admin:

```js
fetch('/api/admin/fetch-runs', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ slot: 'morning' }) }).then((r) => r.text()).then(console.log)
```

It also prepares the alert emails of that slot.

## Seeing the saved keys

The keys are in the table `job_apis`, encrypted with `Encryption__Key`. To read or copy them, for example for the team that deploys the app:

1. **Admin > Settings > "View and edit keys"** (top right). A code goes to the email you are signed in with.
2. Enter the 6 digits and press "Show keys". The fields of the cards now hold the keys.
3. "Copy all keys" copies them. To change one, edit it in its card and press Save.

- **The code** works once, for 10 minutes and 5 tries. At most one a minute and 5 an hour.
- **The keys hide again** after 5 minutes, or with "Hide keys". Every view is in the activity log, without the keys.
- **It needs working email** (`Email__Smtp__Username`, `Email__Smtp__Password`). Without it no code arrives and the keys cannot be shown, but new keys can still be saved.
- **Share keys** through a password manager or an encrypted message, never in a chat, a ticket or a commit.
- **A new server** has its own database, so the keys are entered there once, under Admin > Settings.

## Changing a key

| Key | Expires |
|---|---|
| Bright Data | **21 March 2027** (21-03-2027) |
| Adzuna, SerpApi, RapidAPI | no date known |

1. Create the new key at the provider. Bright Data allows one key per user, so the old one may have to go first.
2. Enter it on the card, Save, then Test. The new key replaces the old one, and the next fetch uses it.
3. Delete the old key at the provider.
4. Update the date above.

An expired or refused key shows "check the key" on the card. After three fetches in a row that failed, the admins get an email. Change a key at once if it was ever visible in a screenshot, a chat or a commit.
