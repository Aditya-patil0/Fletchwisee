# Deploy to production (Hostinger VPS)

Every push to the `main` branch (a merged pull request included) builds the app on GitHub and restarts it on the production VPS at `https://fletchwisee.tech`. The workflow is `.github/workflows/deploy-prod.yml`. The UAT server (AWS) works the same way from the `aws-deploy` branch: see [deploy-aws.md](deploy-aws.md).

## Environments

| | UAT | Production |
|---|---|---|
| Branch | `aws-deploy` | `main` |
| Workflow | `deploy-aws.yml` | `deploy-prod.yml` |
| Server | AWS EC2 (free-tier test) | Hostinger VPS (KVM 1, Ubuntu) |
| Address | `https://43-204-236-34.sslip.io` | `https://fletchwisee.tech` |
| Settings live in | repository variables and secrets | GitHub environment `production` |
| Razorpay, Brevo, Google | test or temporary values | live values, new Brevo credentials |
| Firewall for SSH | opened to the runner for each run | always open, keys only (no passwords) |

**Flow of a change:** feature branch, pull request into `dev` (tests run), merge `dev` into `aws-deploy` (UAT deploys), check it there, then merge `aws-deploy` into `main` (production deploys, after your approval). Never push an untested change straight to `main`: it is the production branch.

Both servers use the same files: `docker-compose.yml` plus `docker-compose.aws.yml` (Caddy and prebuilt images; the name is historical) and the `Caddyfile`, whose address comes from `SITE_ADDRESS` in the server's `.env`. UAT leaves it out and gets its own address by default.

## What the workflow does

1. Builds the backend and frontend Docker images on a GitHub runner (the server never compiles anything).
2. Copies `docker-compose.yml`, `docker-compose.aws.yml` and `Caddyfile`, and the two images, to `~/fletchwisee` on the server. The server's `.env` is never touched and no app secret is in GitHub.
3. Loads the images, runs `docker compose up -d --no-build`, and waits until `/api/health` answers (up to 2 minutes). A failed check prints the last backend log lines and fails the run.

Database migrations run by themselves when the backend starts (`Workers__Enabled=true`).

## Credentials and settings you need

### A. In GitHub: Settings > Environments > New environment `production`

Turn on **Required reviewers** (yourself), so a push waits for your approval before anything reaches production. Also set **Deployment branches and tags** to "Selected branches" with `main`, so no other branch can deploy to production.

**Secret** (environment secret):

| Name | Value |
|---|---|
| `PROD_SSH_KEY` | The whole private key file of the deploy key (`fletchwisee_prod_deploy`), including the `-----BEGIN` and `-----END` lines. PowerShell: `Get-Content $env:USERPROFILE\.ssh\fletchwisee_prod_deploy -Raw \| Set-Clipboard` |

**Variables** (environment variables, none is secret):

| Name | Value |
|---|---|
| `PROD_HOST` | The VPS IP address |
| `PROD_USER` | `deploy` |
| `PROD_SSH_PORT` | Optional, `22` by default |
| `PROD_KNOWN_HOSTS` | The server's key, so the deploy cannot be sent to an impostor: run `ssh-keyscan -t ed25519 <ip>` and paste the line it prints |
| `PROD_GOOGLE_CLIENT_ID` | The same id as `Google__ClientId` in the server's `.env`. Add `https://fletchwisee.tech` to its authorized JavaScript origins |
| `PROD_BUSINESS_NAME`, `PROD_BUSINESS_EMAIL`, `PROD_BUSINESS_PHONE`, `PROD_BUSINESS_ADDRESS` | The same as `Business__*` in the server's `.env`. `PROD_BUSINESS_EMAIL` is `contactus@fletchwisee.tech` |
| `PROD_PAYMENT_LINK_PRO`, `PROD_PAYMENT_LINK_PREMIUM` | The live Razorpay payment page addresses (https only) |
| `PROD_BRANDFETCH_CLIENT_ID`, `PROD_RESUME_ENABLED` | Optional, as in UAT |

### B. On the server: `~/fletchwisee/.env` (mode 600, never in Git)

Start from `.env.example`. Values that differ from local or UAT:

| Name | Production value |
|---|---|
| `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB` and `ConnectionStrings__Default` | A new long password. The database port is not published |
| `App__PublicUrl` | `https://fletchwisee.tech` |
| `AllowedHosts` | `fletchwisee.tech` |
| `SITE_ADDRESS` | `fletchwisee.tech` (Caddy gets the certificate for it) |
| `Proxy__Hops` | `2` (Caddy, then nginx). Leave `Proxy__TrustedNetworks` as in `.env.example` |
| `Google__ClientId` | The production OAuth client id |
| `Jwt__Key` | New: `openssl rand -base64 48`. Do not reuse UAT's |
| `Encryption__Key` | New: `openssl rand -base64 32`. **Back it up outside the server.** Lost or changed, phone numbers and saved API keys cannot be read any more |
| `Admin__Emails` | Your admin email(s) |
| `Email__Smtp__Username`, `Email__Smtp__Password` | The **new Brevo** SMTP login and key |
| `Email__FromAddress` | An address on the domain, for example `alerts@fletchwisee.tech` (a verified sender in Brevo) |
| `Email__MessageIdDomain` | `fletchwisee.tech` |
| `Email__WebhookKey` | `openssl rand -hex 24`; the Brevo webhook is `https://fletchwisee.tech/api/webhooks/brevo?key=<it>` |
| `Send__DailyLimit` | What the Brevo plan allows a day (300 on the free plan) |
| `Workers__Enabled` | `true` |
| `Business__Name`, `Business__Email`, `Business__Phone`, `Business__Address` | The real business details |
| `Razorpay__KeyId`, `Razorpay__KeySecret`, `Razorpay__WebhookSecret` | **Live** keys. The webhook is `https://fletchwisee.tech/api/billing/razorpay/webhook` with the events `payment.captured`, `payment.failed`, `refund.created`, `refund.processed`, `refund.failed` and `refund.speed_changed` |
| `Billing__Gstin`, `Billing__State` | Empty GSTIN until the business has one |

### C. SSH keys (two separate keys)

| Key | Who uses it | Where it lives |
|---|---|---|
| `fletchwisee_prod_admin` | You (and Claude Code from your computer) to log in and set up the server | `~/.ssh/` on your computer. Its public half goes to the `deploy` user, and to `root` until the setup is done |
| `fletchwisee_prod_deploy` | Only the GitHub workflow | Private half in the secret `PROD_SSH_KEY`; public half in the `deploy` user's `authorized_keys` |

Never paste a private key or the server password into a chat, a ticket or a commit.

### D. DNS (Hostinger > Domains > DNS)

| Record | Value |
|---|---|
| `A` `@` | The VPS IP address |
| `CNAME` `www` | `fletchwisee.tech` (optional; add it to the Caddyfile too if you want it to work) |
| Brevo `TXT` and `CNAME` records | The ones Brevo shows when you add the domain (DKIM, and a DMARC record). The domain may have only one SPF `TXT` record, so merge them: `v=spf1 include:<Hostinger's mail host> include:spf.brevo.com ~all`, with the mail host exactly as Hostinger shows it |
| `MX` | Leave Hostinger's, or the mailbox `contactus@fletchwisee.tech` stops receiving mail |

## One-time server setup

Log in as root with the admin key and run this once (Ubuntu 24.04 or later). It creates the `deploy` user, installs Docker, closes everything but SSH, HTTP and HTTPS, and turns off passwords.

```bash
adduser --disabled-password --gecos "" deploy
usermod -aG docker deploy 2>/dev/null || true
install -d -m 700 -o deploy -g deploy /home/deploy/.ssh
# paste both PUBLIC keys (admin and deploy), one per line:
nano /home/deploy/.ssh/authorized_keys && chown deploy:deploy /home/deploy/.ssh/authorized_keys && chmod 600 /home/deploy/.ssh/authorized_keys

apt-get update && apt-get -y upgrade
curl -fsSL https://get.docker.com | sh        # if this fails on a new Ubuntu: apt-get install -y docker.io docker-compose-v2
usermod -aG docker deploy

ufw allow 22/tcp && ufw allow 80/tcp && ufw allow 443/tcp && ufw --force enable
fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile && echo '/swapfile none swap sw 0 0' >> /etc/fstab
apt-get install -y unattended-upgrades

# After logging in as deploy with the key works, turn off passwords. Root stays reachable with the admin key only
# (deploy has no sudo on purpose: the GitHub key must not be a way to become root). A drop-in file is used because
# the cloud images ship files in /etc/ssh/sshd_config.d that can override the main file.
cat > /etc/ssh/sshd_config.d/00-fletchwisee-hardening.conf <<'CONF'
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin prohibit-password
PubkeyAuthentication yes
CONF
sshd -t && systemctl reload ssh
```

**State of the production server (2 January 2027):** this setup is done on `147.79.71.203` (Ubuntu 26.04 LTS, Docker 29 and Compose 5), with the `.env` created (secrets generated on the server, the values marked `CHANGE_ME` still to be filled in by the owner) and a daily backup at 02:30 (`~/backup.sh`, 14 days kept in `~/backups`; it only works once the stack has run once, and it still needs copying off the server).

Then, as `deploy`: `mkdir ~/fletchwisee`, create `~/fletchwisee/.env` (section B) and `chmod 600` it. The first push to `main` does the rest. Check that the point where you log in as `deploy` works **before** you turn off root login and passwords, or you lock yourself out (Hostinger's browser console is the way back in).

## Backups

Hostinger's free backups are weekly, and the database holds users and payments. Add a daily dump and copy it off the server:

```bash
# crontab -e as deploy: every day at 02:30, keep 14 days
30 2 * * * cd ~/fletchwisee && docker compose exec -T db pg_dump -U "$(grep ^POSTGRES_USER .env | cut -d= -f2)" "$(grep ^POSTGRES_DB .env | cut -d= -f2)" | gzip > ~/backups/jobalert-$(date +\%F).sql.gz && find ~/backups -name 'jobalert-*.sql.gz' -mtime +14 -delete
```

Make `~/backups` first, copy it to storage outside the VPS, and try a restore once. A backup nobody restored is a guess.

## Running and rolling back

- **Push** (or merge) to `main`: the run waits for your approval, then starts. Watch it in the repository's Actions tab. A first run takes about 8 minutes, later ones 3 to 5.
- **By hand:** the *Run workflow* button, once the workflow file is on the default branch.
- **A bad release:** revert the commit on `main` (a new run deploys the reverted code), or re-run the last good run from the Actions tab. Migrations are not undone, so a release with a migration needs a new migration to go back.
- **One run at a time.** A second push waits for the first.
- **Teardown:** delete the environment `production` with its secret and variables, the deploy key from the server's `authorized_keys`, and then the VPS.
