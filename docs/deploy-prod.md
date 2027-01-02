# Deploy to production (Hostinger VPS)

Every push to the `main` branch (a merged pull request included) builds the app on GitHub and restarts it on the production VPS at `https://fletchwisee.tech`, after an approval. The workflow is `.github/workflows/deploy-prod.yml`. The UAT server (AWS) works the same way from the `aws-deploy` branch: see [deploy-aws.md](deploy-aws.md).

This page is the whole story: how a deploy works, how the server was set up, every credential and where it comes from, the outside services (Google, Brevo, Razorpay, DNS), the daily operations, and what to do when something breaks.

## Contents

1. [Environments and the release flow](#environments-and-the-release-flow)
2. [How a deploy works](#how-a-deploy-works)
3. [Setting it up from nothing](#setting-it-up-from-nothing) (checklist)
4. [Credentials reference](#credentials-reference)
5. [Outside services](#outside-services): domain and DNS, Google, Brevo, Razorpay
6. [One-time server setup](#one-time-server-setup)
7. [Daily operations](#daily-operations): releasing, rolling back, logs, restarting, changing settings, backups and restore, rotating secrets
8. [Troubleshooting](#troubleshooting)
9. [Security notes](#security-notes)
10. [State of production](#state-of-production)

## Environments and the release flow

| | UAT | Production |
|---|---|---|
| Branch | `aws-deploy` | `main` |
| Workflow | `deploy-aws.yml` | `deploy-prod.yml` |
| Server | AWS EC2 (free-tier test, 1 GB) | Hostinger VPS, KVM 1 (1 vCPU, 4 GB, 50 GB), Mumbai, Ubuntu 26.04 LTS |
| Address | `https://43-204-236-34.sslip.io` | `https://fletchwisee.tech` |
| Settings live in | repository variables and secrets | variables and secrets named `PROD_*`, ideally in the GitHub environment `production` |
| Razorpay, Brevo, Google | test or temporary values | live values, their own Brevo account and Google client |
| SSH to the server | port 22 opened to the runner for each run | port 22 always open, keys only (no passwords) |
| Approval before a deploy | none | required reviewers on the environment `production` |

**The release flow:** feature branch, pull request into `dev` (tests run), merge `dev` into `aws-deploy` (UAT deploys), check it there, then merge `aws-deploy` into `main` (production deploys, after your approval). `main` is the production branch: never push an untested change straight to it.

**Protect `main`** (GitHub > Settings > Branches): require a pull request and the passing `tests.yml` jobs before a merge. Every merge to `main` goes to production, so this is the second safety net after the approval.

## How a deploy works

The server **receives**; it never pulls. GitHub builds the images on its own machine and pushes them to the server over SSH. There is no image registry.

```
push or merge to main
      |
      v
GitHub Actions (a temporary Ubuntu machine)
  1. the job waits for your approval (environment "production")
  2. checks that PROD_HOST, PROD_USER, PROD_GOOGLE_CLIENT_ID and PROD_SSH_KEY exist
  3. builds the backend image and the frontend image
       (the frontend build bakes in the public PROD_* variables: Google client id,
        business details, payment links, Brandfetch id, resume switch)
  4. saves each image as a file (backend.tar.gz, frontend.tar.gz)
  5. connects to the VPS as "deploy" with PROD_SSH_KEY, checking the server's key against PROD_KNOWN_HOSTS
  6. copies, with scp:
       docker-compose.yml, docker-compose.aws.yml, Caddyfile  ->  ~/fletchwisee/
       the two image files                                    ->  /tmp/
      |
      v
The VPS
  7. docker load                           turns the files into local images
  8. docker compose up -d --no-build       starts db, backend, frontend, caddy
  9. health check                          asks /api/health for up to 2 minutes; on failure it prints the backend log and the run fails
 10. docker image prune                    removes old images
```

- **Never touched by a deploy:** `~/fletchwisee/.env` (every secret lives only there), the database volume `pgdata`, and Caddy's certificate volume `caddy_data`.
- **Migrations** run by themselves when the backend starts (`Workers__Enabled=true`). There is no separate migration step.
- **The four containers:** `db` (Postgres 16, port not published), `backend` (ASP.NET Core and the workers, port not published), `frontend` (nginx, reached only through Caddy) and `caddy` (ports 80 and 443, the HTTPS certificate). Both servers use the same files: `docker-compose.yml` plus `docker-compose.aws.yml` (Caddy and prebuilt images; the name is historical) and the `Caddyfile`, whose address comes from `SITE_ADDRESS` in the server's `.env`. UAT leaves it out and gets its own address by default.
- **Why no registry:** nothing to pay for or to log in to, and the 4 GB server never compiles .NET or the frontend. The price: each deploy sends the whole image (a few hundred MB), and the SSH port has to stay open to the internet. If deploys get too slow, push the images to GitHub's registry (GHCR) and let the server pull only the changed layers.
- **Concurrency:** one deploy at a time; a second push waits for the first.
- **A first run** takes about 8 minutes, later ones 3 to 5 (the build is cached).

## Setting it up from nothing

An ordered checklist. Each item says who does it and where the detail is.

| # | What | Who | Detail |
|---|---|---|---|
| 1 | Buy the VPS (Ubuntu, no control panel, no extras such as Docker manager or malware scanner) and the domain | you | [Domain and DNS](#domain-and-dns) |
| 2 | Make two SSH key pairs and add the admin public key to the VPS | you | [SSH keys](#c-ssh-keys-two-separate-keys) |
| 3 | Run the one-time server setup | Claude Code or you | [One-time server setup](#one-time-server-setup) |
| 4 | Point the domain at the VPS (`A` record) | you | [Domain and DNS](#domain-and-dns) |
| 5 | Create the Google project and OAuth client | you | [Google sign-in](#google-sign-in) |
| 6 | Create the Brevo account, verify the domain and sender, make an SMTP key | you | [Brevo](#brevo) |
| 7 | Fill the server `.env` | you (secrets), Claude Code (the rest) | [B. The server `.env`](#b-on-the-server-fletchwiseeenv-mode-600-never-in-git) |
| 8 | Add the `PROD_*` variables and the secret in GitHub, create the environment `production` with required reviewers | you | [A. GitHub](#a-in-github-settings-environments-production) |
| 9 | Push to `main` (or run the workflow), approve it | you | [Releasing](#releasing) |
| 10 | Check the site, sign in, check the logs | you, Claude Code | [Checks after a deploy](#checks-after-a-deploy) |
| 11 | Add the Brevo webhook and the Razorpay keys and webhook | you | [Brevo](#brevo), [Razorpay](#razorpay) |
| 12 | Back up `Encryption__Key`, copy database backups off the server | you | [Backups](#backups-and-restore) |

## Credentials reference

### A. In GitHub: Settings > Environments > `production`

Create the environment `production` and turn on **Required reviewers** (yourself), so a run waits for your approval before anything reaches production. Set **Deployment branches and tags** to "Selected branches" with `main`, so no other branch can deploy to production.

Repository-level secrets and variables (Settings > Secrets and variables > Actions) also work for the workflow, with the same names, but only an environment gives the approval step. Do not reuse the UAT names (`EC2_*`, `AWS_*`, `GOOGLE_CLIENT_ID`, ...): production only reads the `PROD_*` ones.

**Secret:**

| Name | Value |
|---|---|
| `PROD_SSH_KEY` | The whole private key file of the deploy key (`fletchwisee_prod_deploy`), including the `-----BEGIN` and `-----END` lines. PowerShell: `Get-Content $env:USERPROFILE\.ssh\fletchwisee_prod_deploy -Raw \| Set-Clipboard` |

**Variables** (none is secret; they are built into the page or name the server):

| Name | Value |
|---|---|
| `PROD_HOST` | The VPS IP address (`147.79.71.203`) |
| `PROD_USER` | `deploy` |
| `PROD_SSH_PORT` | Optional, `22` by default |
| `PROD_KNOWN_HOSTS` | The server's key, so a deploy can never be sent to an impostor: `ssh-keyscan -t ed25519 <ip>`, paste the line it prints. For a port other than 22 the line must start with `[ip]:port` |
| `PROD_GOOGLE_CLIENT_ID` | The same id as `Google__ClientId` in the server's `.env` |
| `PROD_BUSINESS_NAME`, `PROD_BUSINESS_EMAIL`, `PROD_BUSINESS_PHONE`, `PROD_BUSINESS_ADDRESS` | The same as `Business__*` in the server's `.env`. They fill the policy and contact pages, which Razorpay reads before it allows live payments. `PROD_BUSINESS_EMAIL` is `contactus@fletchwisee.tech` |
| `PROD_PAYMENT_LINK_PRO`, `PROD_PAYMENT_LINK_PREMIUM` | The live Razorpay payment page addresses (https only). Without them the Upgrade buttons say "Coming soon" (UAT has defaults; production has none) |
| `PROD_BRANDFETCH_CLIENT_ID`, `PROD_RESUME_ENABLED` | Optional, as in UAT |

A change to any of these reaches users only with the next deploy, because Vite builds them into the page.

### B. On the server: `~/fletchwisee/.env` (mode 600, never in Git)

Start from `.env.example`. The server's file was created by the setup, with the secrets generated on the server itself (they were never printed or sent anywhere). Values that differ from local or UAT:

| Name | Production value |
|---|---|
| `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB` and `ConnectionStrings__Default` | `app`, a new long random password, `jobalert`, and the connection string with that same password. The database port is not published |
| `App__PublicUrl` | `https://fletchwisee.tech`. Unsubscribe links in every email start with it; without it no email is sent |
| `AllowedHosts` | `fletchwisee.tech` (the API answers only for this host name) |
| `SITE_ADDRESS` | `fletchwisee.tech` (Caddy gets the certificate for it) |
| `Proxy__TrustedNetworks`, `Proxy__Hops` | The private networks as in `.env.example`, and `2` hops (Caddy, then nginx). A wrong value lets clients fake their address or makes all users share one rate limit |
| `Workers__Enabled` | `true` (workers, recovery and migrations) |
| `Google__ClientId` | The production OAuth client id |
| `Jwt__Key` | New: `openssl rand -base64 48`. Do not reuse UAT's. Changing it signs everyone out and breaks old unsubscribe links |
| `Encryption__Key` | New: `openssl rand -base64 32`. **Back it up outside the server.** Lost or changed, phone numbers and saved job API keys cannot be read any more |
| `Admin__Emails` | Comma-separated. These accounts become admin at their first sign-in |
| `Email__Smtp__Username`, `Email__Smtp__Password` | The Brevo SMTP login and SMTP key |
| `Email__FromAddress` | `contactus@fletchwisee.tech`, the same address as the Hostinger mailbox, so the verification mail Brevo sends for the sender arrives there. Every email the app sends (alerts, receipts, confirmation codes) comes from it |
| `Email__MessageIdDomain` | `fletchwisee.tech` |
| `Email__WebhookKey` | Random (`openssl rand -hex 24`). It is the secret in the Brevo webhook address |
| `Send__DailyLimit` | What the Brevo plan allows a day (300 on the free plan) |
| `Business__Name`, `Business__Email`, `Business__Phone`, `Business__Address` | The real business details (they also appear as the seller on receipts) |
| `Razorpay__WebhookSecret` | The secret of the **Live** webhook. Payments stay off until it is real. Only the webhook secret is used: `Razorpay__KeyId`, `__KeySecret` and `__Plans__*` are no longer read (plans are bought through the payment pages). The webhook is `https://fletchwisee.tech/api/billing/razorpay/webhook` with the events `payment.captured`, `payment.failed`, `refund.created`, `refund.processed`, `refund.failed` and `refund.speed_changed` |
| `Billing__Gstin`, `Billing__State` | Empty GSTIN until the business has one; `Maharashtra` |

After editing the file, apply it with `docker compose -f docker-compose.yml -f docker-compose.aws.yml up -d` in `~/fletchwisee` (containers whose settings changed are recreated). A change of `POSTGRES_PASSWORD` alone does not change the password inside an existing database.

### C. SSH keys (two separate keys)

| Key | Who uses it | Where it lives |
|---|---|---|
| `fletchwisee_prod_admin` | You (and Claude Code from your computer) to log in and maintain the server | `~/.ssh/` on your computer. Its public half is in `authorized_keys` of `root` and `deploy` |
| `fletchwisee_prod_deploy` | Only the GitHub workflow | Private half in the secret `PROD_SSH_KEY`; public half in the `authorized_keys` of `deploy` |

Make them on your computer with `ssh-keygen -t ed25519 -N "" -C "<name>" -f ~/.ssh/<file>`. Never paste a private key, the server password or any secret into a chat, a ticket or a commit.

## Outside services

### Domain and DNS

The domain is `fletchwisee.tech`, bought at Hostinger (two "e"s; `fletchwise.com` with one belongs to somebody else). Hostinger > Domains > DNS records:

| Record | Value |
|---|---|
| `A` `@` | The VPS IP address, TTL 300. Delete any old parking `A` and any `AAAA` for `@` that points elsewhere |
| `CNAME` `www` | `fletchwisee.tech`, optional. If you add it, add `www.fletchwisee.tech` to the `Caddyfile` too, or it has no certificate |
| `MX` | Leave Hostinger's (`mx1.hostinger.com`, `mx2.hostinger.com`), or the mailbox `contactus@fletchwisee.tech` stops receiving mail |
| Brevo `TXT` and `CNAME` records | The ones Brevo shows for the domain (brevo-code, DKIM, DMARC) |
| SPF `TXT` | The domain may have only one. Merge Hostinger's mail and Brevo: `v=spf1 include:<Hostinger's mail host> include:spf.brevo.com ~all`, with the host exactly as Hostinger shows it |

Check from any computer: `nslookup fletchwisee.tech 8.8.8.8` must answer the VPS address only. Caddy can get the HTTPS certificate only when this is true, because Let's Encrypt connects to the domain.

The mailbox `contactus@fletchwisee.tech` (Hostinger email) receives support and cancellation mails and is the address shown on the policy pages and the Razorpay pages. **Renew the domain on time:** if it lapses, sign-in, email and the site all stop. Check the renewal price before you claim a free first year.

### Google sign-in

1. In Google Cloud make a project (production has its own), then **APIs & Services > Credentials > Create credentials > OAuth client ID**, type **Web application**. No client secret is used.
2. Under **Authorized JavaScript origins** add `https://fletchwisee.tech` (no trailing slash, no path).
3. On the consent screen (Google Auth Platform): app name, support email, authorized domain `fletchwisee.tech`, home page `https://fletchwisee.tech`, privacy policy `https://fletchwisee.tech/legal/privacy`, terms `https://fletchwisee.tech/legal/terms`. Set the publishing status to **In production**; in "Testing" only listed test users can sign in. Email and profile access need no Google review.
4. Put the client id in `PROD_GOOGLE_CLIENT_ID` (GitHub) and `Google__ClientId` (server). The two must be equal. The build bakes the first one into the page, the API checks the second one.

If the project belongs to another Google account you cannot open it ("Request access", missing `resourcemanager.projects.get`): use the right account, ask the owner for Owner or Editor, or make your own project.

### Brevo

Brevo sends the alert emails, the receipts and the confirmation codes. One Brevo account for production, not shared with UAT.

1. **SMTP login and key:** Brevo > SMTP & API > SMTP. The login is the account email or `xxxx@smtp-brevo.com`; generate an **SMTP key** (not the API key) and copy it at once. They go in `Email__Smtp__Username` and `Email__Smtp__Password` on the server. Host `smtp-relay.brevo.com`, port 587 and STARTTLS are the defaults of the app.
2. **Domain:** Senders, Domains & Dedicated IPs > Domains > add `fletchwisee.tech`, and add the DNS records Brevo shows (see the table above). Without DKIM and DMARC the alerts land in spam.
3. **Sender:** Senders, Domains & Dedicated IPs > Senders > Add a sender `contactus@fletchwisee.tech` (it is `Email__FromAddress`). Brevo mails a link to that address; open it in the Hostinger mailbox (webmail) and click it. A new Brevo account may have to be activated before it sends
4. **Daily limit:** the free plan is 300 emails a day. `Send__DailyLimit` must equal what the plan allows. The admin Health page warns when the alert times of all users add up to more.
5. **Webhook** (bounces and complaints), after the site is live: Brevo > Transactional > Settings > Webhooks > Add a webhook. URL `https://fletchwisee.tech/api/webhooks/brevo?key=<Email__WebhookKey>`. Print the key in your own terminal, never in a chat:
   `ssh -i $env:USERPROFILE\.ssh\fletchwisee_prod_admin deploy@<ip> "grep ^Email__WebhookKey ~/fletchwisee/.env"`.
   Events to tick: hard bounce, invalid email, blocked, marked as spam, unsubscribed. Leave delivered, opened, clicked and soft bounce off (the app ignores them). The endpoint answers 204 for the right key and 401 for a wrong or missing key; if you change the key, change the address in Brevo too. What the events do: [workers.md](workers.md#w3-send-worker).
6. **Rotate the SMTP key** whenever it was seen anywhere outside the server's `.env`: make a new one in Brevo, replace the value on the server, apply the `.env` (see [Changing a setting](#changing-a-setting)), then delete the old key in Brevo.

### Razorpay

Paid plans are bought on Razorpay **payment pages** (`rzp.io` links), not through our own checkout. The app sends the user there from the Upgrade button, after a dialog that asks them to pay with the same email they sign in with.

1. **Pages:** one live payment page per plan (Pro ₹399, Premium ₹799). Their addresses go in `PROD_PAYMENT_LINK_PRO` and `PROD_PAYMENT_LINK_PREMIUM`. Put `contactus@fletchwisee.tech` in their contact and refund texts, and use a readable theme (dark text on a dark background is unreadable).
2. **Keys:** Account & Settings > API keys, **live** mode: `Razorpay__KeyId` and `Razorpay__KeySecret` on the server.
3. **Webhook:** Account & Settings > Webhooks > Add new webhook. URL `https://fletchwisee.tech/api/billing/razorpay/webhook`, a secret you make up (it is `Razorpay__WebhookSecret` on the server, the same text), and the single event **`payment.captured`**. Without the three values the endpoint answers 503 and no plan is ever switched on.
4. **What happens at a payment:** Razorpay calls the webhook, the backend finds the user by the payer's email, picks the plan by the amount (399 or 799), and switches it on for **30 days** with no renewal; the receipt email follows within a minute. The plan ends by itself (`SubscriptionExpiry`, hourly). A payment from another email, or of another amount, is stored as "to review": an admin finds it in Admin > Plans & billing > payments and sets the plan on the Users page. Details: [backend-architecture.md](backend-architecture.md#billing).
5. **Before live payments** Razorpay reviews the site: the policy pages (`/legal/terms`, `/privacy`, `/refunds`, `/contact`, already built) must show the real business name, email, phone and a full address (`Business__*` and `PROD_BUSINESS_*`). `India` alone is not an address. The name on customers' statements follows the registered account holder; ask Razorpay support what a proprietorship shows.

## One-time server setup

Done on `147.79.71.203` on 2 January 2027. Log in as root with the admin key and run this once (Ubuntu 24.04 or later). It creates the `deploy` user, installs Docker, closes everything but SSH, HTTP and HTTPS, adds swap and automatic security updates, and turns off passwords.

```bash
adduser --disabled-password --gecos "" deploy
install -d -m 700 -o deploy -g deploy /home/deploy/.ssh
# paste both PUBLIC keys (admin and deploy), one per line:
nano /home/deploy/.ssh/authorized_keys && chown deploy:deploy /home/deploy/.ssh/authorized_keys && chmod 600 /home/deploy/.ssh/authorized_keys

apt-get update && apt-get -y upgrade
apt-get install -y curl ca-certificates ufw unattended-upgrades
curl -fsSL https://get.docker.com | sh        # if it fails on a new Ubuntu: apt-get install -y docker.io docker-compose-v2
usermod -aG docker deploy                     # deploy runs Docker without sudo; it has no sudo on purpose

ufw allow 22/tcp && ufw allow 80/tcp && ufw allow 443/tcp && ufw --force enable
fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile && echo '/swapfile none swap sw 0 0' >> /etc/fstab
install -d -o deploy -g deploy /home/deploy/fletchwisee /home/deploy/backups
```

Check that `deploy` can log in with **both** keys and run `docker ps` **before** the last step, or you lock yourself out (Hostinger's Web console is the way back in):

```bash
# Turn off passwords. Root stays reachable with the admin key only. deploy has no sudo, so the GitHub key can never become root.
# A drop-in file is used because the cloud images ship files in /etc/ssh/sshd_config.d that can override the main file.
cat > /etc/ssh/sshd_config.d/00-fletchwisee-hardening.conf <<'CONF'
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin prohibit-password
PubkeyAuthentication yes
CONF
sshd -t && systemctl reload ssh
```

Then, as `deploy`, create `~/fletchwisee/.env` (section B, `chmod 600`) and the backup script and cron line below. The first deploy does the rest.

## Daily operations

All server commands run in `~/fletchwisee` as `deploy`. Log in with `ssh -i $env:USERPROFILE\.ssh\fletchwisee_prod_admin deploy@<ip>`. Short form used below: `C="docker compose -f docker-compose.yml -f docker-compose.aws.yml"`.

### Releasing

1. Merge `aws-deploy` into `main` with a pull request (after UAT looked right). The workflow starts.
2. Actions > the run > **Review deployments**, tick `production`, **Approve and deploy**.
3. Wait for the green run. Its last step waits for the health check.
4. Check the site ([below](#checks-after-a-deploy)).

To redeploy the same code (for example after a GitHub variable changed): Actions > Deploy to production > **Run workflow** on `main`.

### Checks after a deploy

```bash
$C ps                                                           # four containers Up, db healthy
$C exec -T frontend wget -qO- --header "Host: fletchwisee.tech" http://127.0.0.1/api/health </dev/null   # {"status":"healthy"}
$C logs --tail 100 backend                                      # no errors after "Now listening"
```

From any computer: `https://fletchwisee.tech` opens with a valid certificate, `http://` redirects to `https://`, and `https://fletchwisee.tech/api/health` answers `{"status":"healthy"}`. Then sign in with Google, and open Admin > Health, which lists what needs attention (email not set up, a failed fetch, a payment to review).

### Rolling back

Revert the bad commit on `main` (a pull request or `git revert`): the next run deploys the reverted code. Or re-run the last good run from the Actions tab. **Migrations are not undone**: a release that added a migration needs a new migration to go back, or a restore of the backup taken before it.

### Logs and restarting

```bash
$C logs -f --tail 100 backend          # follow the backend (also caddy, frontend, db)
$C restart backend                     # restart one container
$C up -d                               # apply a changed .env (recreates what changed)
docker system df                       # disk used by images and volumes
```

### Changing a setting

Server setting: edit `~/fletchwisee/.env` (`nano`), then `$C up -d`. Setting baked into the page (`PROD_*` variables, Google client id on the page, business details, payment links): change the GitHub variable and redeploy. The pairs that must stay equal: `PROD_GOOGLE_CLIENT_ID` and `Google__ClientId`; `PROD_BUSINESS_*` and `Business__*`.

### Backups and restore

Hostinger's free backups are weekly, and the database holds users and payments. A daily dump is set up for `deploy` (`~/backup.sh`, cron at 02:30, 14 days kept in `~/backups`):

```bash
#!/bin/bash
set -euo pipefail
cd ~/fletchwisee
U=$(grep '^POSTGRES_USER=' .env | cut -d= -f2-); D=$(grep '^POSTGRES_DB=' .env | cut -d= -f2-)
out=~/backups/jobalert-$(date +%F).sql.gz
docker compose -f docker-compose.yml -f docker-compose.aws.yml exec -T db pg_dump -U "$U" "$D" | gzip > "$out.tmp"
mv "$out.tmp" "$out"
find ~/backups -name 'jobalert-*.sql.gz' -mtime +14 -delete
# crontab:  30 2 * * * /home/deploy/backup.sh >> /home/deploy/backups/backup.log 2>&1
```

The dump stays on the same server, so **copy `~/backups` to storage outside the VPS** (another machine, an object store) and **try a restore once**, because an untested backup is a guess. To restore a dump into an empty database:

```bash
$C stop backend
$C exec -T db psql -U app -d postgres -c "DROP DATABASE jobalert" -c "CREATE DATABASE jobalert" </dev/null
gunzip -c ~/backups/jobalert-YYYY-MM-DD.sql.gz | $C exec -T db psql -U app -d jobalert
$C up -d
```

Also keep a copy of `Encryption__Key` outside the server. The dump holds the encrypted phone numbers and job API keys, which are unreadable without it.

### Rotating secrets

| Secret | How | Effect |
|---|---|---|
| Brevo SMTP key | New key in Brevo, replace `Email__Smtp__Password`, `$C up -d`, delete the old key | None for users |
| `Email__WebhookKey` | New value in `.env`, `$C up -d`, update the address of the Brevo webhook | Bounces are not recorded between the two steps |
| `Razorpay__*` | Replace in `.env` and in the Razorpay webhook, `$C up -d` | Payments wait between the steps |
| `Jwt__Key` | Replace, `$C up -d` | Everyone is signed out; unsubscribe links in sent emails stop working |
| `PROD_SSH_KEY` / deploy key | Make a new pair, replace the public key in `deploy`'s `authorized_keys`, replace the GitHub secret, delete the old key | None |
| `Encryption__Key` | **Do not change it.** Phone numbers and saved job API keys become unreadable | Users re-enter phone numbers, admins re-enter API keys |

### Server maintenance

Security updates install by themselves (`unattended-upgrades`). Once a month log in as root, run `apt-get update && apt-get -y upgrade`, and reboot when it asks (`reboot`; Docker starts again by itself and the containers come back). Check `df -h /` and `free -m`: the KVM 1 plan has 4 GB of memory, and the app used about 0.8 GB after the first deploy. Move to KVM 2 if the fetch runs and the alert sending start to overlap or the dashboard gets slow.

## Troubleshooting

| What you see | Likely cause and fix |
|---|---|
| The run is **Waiting** and does not start | It waits for your approval: open the run and click Review deployments. Or the environment `production` does not exist yet |
| Step "Check the settings" fails | A `PROD_*` variable or the secret `PROD_SSH_KEY` is missing (the log names it). Add it where the error says |
| `ssh: connect to host ... port 22: Connection timed out` in "Send the files and images" | The runner's packets never reached the server (the server's own log shows no attempt from GitHub, and its firewall allows port 22). It happened once; **re-running the failed jobs** worked. If it keeps happening: ask Hostinger whether they block GitHub Actions addresses on port 22, try another SSH port (add it to `sshd` and `ufw`, set `PROD_SSH_PORT`, and make `PROD_KNOWN_HOSTS` start with `[ip]:port`), or change to a pull-based deploy |
| `Permission denied (publickey)` | The secret `PROD_SSH_KEY` is not the deploy key, lost its line breaks, or the public half is missing from `deploy`'s `authorized_keys` |
| `Host key verification failed` | `PROD_KNOWN_HOSTS` is wrong (re-run `ssh-keyscan -t ed25519 <ip>`) or the server was reinstalled, which makes a new key |
| "The API did not become healthy" | The run prints the backend log. Usual causes: `.env` missing or still `CHANGE_ME`, a `Jwt__Key` or `Encryption__Key` that is a dummy (the app refuses to start), a wrong connection string or password, a failed migration |
| Browser says "not secure" or the certificate fails | DNS does not point to the VPS yet (`nslookup fletchwisee.tech 8.8.8.8`), ports 80 or 443 are closed (`ufw status`), or `SITE_ADDRESS` is wrong. Look at `$C logs caddy` |
| Google sign-in does nothing or says the origin is not allowed | `https://fletchwisee.tech` is missing in the client's authorized origins, the consent screen is in Testing, or `PROD_GOOGLE_CLIENT_ID` differs from `Google__ClientId`. A changed id needs a redeploy. Google can take minutes to apply a change |
| The API answers 400 or "Invalid host" | `AllowedHosts` does not match the domain |
| Everyone shares one rate limit, or the address in logs is always a Docker one | `Proxy__Hops` is not 2, or `Proxy__TrustedNetworks` does not include the Docker network |
| No emails arrive | Check the Brevo domain and sender are verified, the SMTP login and key, `Email__FromAddress`, `App__PublicUrl` (no URL means nothing is sent), the daily limit, and Admin > Health for "emails stuck or failed". A new Brevo account may wait for activation |
| Emails go to spam | DKIM, SPF and DMARC are missing or wrong; only one SPF record is allowed |
| The Brevo webhook shows errors in Brevo | 401: wrong key in the address. 404: `Email__WebhookKey` is empty on the server |
| Razorpay says the webhook fails | 400: the secret in Razorpay and `Razorpay__WebhookSecret` differ. 503: the three `Razorpay__*` values are not real |
| A user paid and has no plan | The email on the payment page is not their sign-in email, or the amount is not 399 or 799. Find the payment in Admin > Plans & billing (status review) and set the plan on the Users page |
| `docker: permission denied` | The user is not in the `docker` group (`usermod -aG docker deploy`, then log in again) |
| Disk filling up | `docker system df`, `docker image prune -a` for old images, and delete old backups you have already copied |
| Locked out of the server | Hostinger panel > Web console (logs in as root without SSH), fix `authorized_keys` or the `sshd` drop-in |

## Security notes

- **Secrets** are only in the server's `.env` (mode 600) and in the GitHub secret. Nothing secret is in Git, in the build, or in the images; the values in `PROD_*` variables are public by design (they end up in the page).
- **SSH:** keys only, no passwords, root only with the admin key, and the GitHub key belongs to a user without sudo. Its power is limited to Docker on this server: guard `PROD_SSH_KEY`.
- **Network:** only ports 22, 80 and 443 are open (`ufw`). The database and the backend are not published.
- **Approval and branch rules** are your protection against a bad or malicious merge reaching users: keep required reviewers on the environment and a pull-request rule on `main`.
- **Exposed secret:** anything pasted into a chat, a ticket or a screenshot counts as exposed. Rotate it (table above).
- **Privacy:** the database holds names, emails and encrypted phone numbers. Backups have the same data; store them accordingly.

## State of production

As of 2 January 2027:

- **Live** at `https://fletchwisee.tech` on `147.79.71.203`: four containers healthy, valid Let's Encrypt certificate, http redirects to https, 25 migrations applied, Google sign-in works.
- **Server:** Ubuntu 26.04 LTS, Docker 29, Compose 5, `ufw` on, 2 GB swap, automatic security updates, passwords off, daily backup cron at 02:30.
- **Deploy:** `deploy-prod.yml` runs on `main` after approval. The first run failed once on an SSH timeout from the runner and passed on the re-run.
- **Brevo:** SMTP login and key are on the server. **Still to do:** verify the domain and the sender in Brevo (DNS records), add the webhook, and rotate the SMTP key that was pasted into a chat.
- **Razorpay:** the payment pages exist; the three `Razorpay__*` values, the `payment.captured` webhook, the contact email on the pages and a real full business address are **still to do** before live payments.
- **Backups:** the dump runs on the server; copying it off the server and a restore test are **still to do**. `Encryption__Key` must be backed up outside the server.
- **Protection:** required reviewers on the environment `production`, deployment branches limited to `main`, and a pull-request rule on `main` are **to be confirmed in GitHub**.
