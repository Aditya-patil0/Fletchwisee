# Deploying to EC2 (prod branch)

One EC2 host runs the whole stack with `docker-compose.prod.yml`: Caddy (HTTPS) -> nginx frontend -> backend -> PostgreSQL. Only Caddy is open to the internet. Local development still uses `docker-compose.yml` and `.env`.

## Why this differs from the dev compose

- **HTTPS is required.** The session cookie is `Secure` outside Development, and Google sign-in and Razorpay need HTTPS. Caddy gets and renews a Let's Encrypt certificate by itself.
- **Two proxies,** so the backend gets `Proxy__Hops=2` (Caddy, then nginx). Without it every user would share one rate-limit address.
- **`restart: unless-stopped`** on every service, so the stack comes back after a reboot.
- **Workers are always on** (`Workers__Enabled=true`): they run migrations, recovery, fetch, prepare and send. Run only one backend instance.

## One-time setup

1. **EC2.** Ubuntu 22.04/24.04, `t3.small` or bigger (2 GB RAM; building .NET and Node on 1 GB fails unless you add swap), 20 GB or more of gp3 disk. Attach an **Elastic IP**.
2. **Security group.** Inbound 80 and 443 from anywhere, 22 from your IP only. Nothing else (not 5432, not 8080).
3. **DNS.** An `A` record for your domain to the Elastic IP.
4. **Docker.**
   ```bash
   curl -fsSL https://get.docker.com | sudo sh
   sudo usermod -aG docker $USER   # log out and in again
   ```
5. **Code and secrets.**
   ```bash
   git clone <repo-url> fletchwise && cd fletchwise && git checkout prod
   cp .env.production.example .env.production
   nano .env.production            # fill every <...>; generate keys with the openssl commands in the file
   chmod 600 .env.production
   ```
6. **Start.**
   ```bash
   docker compose -f docker-compose.prod.yml --env-file .env.production up -d --build
   docker compose -f docker-compose.prod.yml logs -f backend    # wait for the migrations to finish
   curl https://<domain>/api/health                              # {"status":"healthy"}
   ```

## Outside services to configure with the real domain

| Service | Setting |
|---|---|
| Google Cloud | OAuth client, Authorized JavaScript origin `https://<domain>`. Client id into `Google__ClientId`, then rebuild (it is built into the page) |
| Brevo | Verify the sending domain (SPF, DKIM, DMARC). Webhook `https://<domain>/api/webhooks/brevo?key=<Email__WebhookKey>` for hard bounce, invalid email, blocked, spam, unsubscribed |
| Razorpay | Live keys only after approval. Webhook `https://<domain>/api/billing/razorpay/webhook`. Plan ids into `Razorpay__Plans__*`. Policy pages are at `/legal/...` |
| Uptime monitor | Point one at `https://<domain>/api/health` (503 when the database is down) |

## Updating

```bash
cd fletchwise && git pull origin prod
docker compose -f docker-compose.prod.yml --env-file .env.production up -d --build
```

Migrations run at backend start. A change to a `VITE_*` or `Business__*` value needs the rebuild too.

## Backups (do this before real users)

The data is the `pgdata` Docker volume, on the instance's disk. Daily dump to S3 (give the instance an IAM role that can write the bucket) or at least to disk:

```bash
docker compose -f docker-compose.prod.yml --env-file .env.production exec -T db \
  pg_dump -U app jobalert | gzip > /home/ubuntu/backups/jobalert-$(date +%F).sql.gz
```

Run it from `crontab -e`, and also enable EBS snapshots. Keep a copy of `Encryption__Key` and `Jwt__Key` somewhere safe (password manager): without the encryption key, saved phone numbers cannot be read.

## Notes

- The Free-tier Brevo plan sends 300 emails a day (`Send:DailyLimit`).
- The prod compose forces `Workers__Enabled=true`; without workers nothing is fetched or sent.
- If `docker compose` fails with "variable is not set", the `--env-file .env.production` flag is missing.
