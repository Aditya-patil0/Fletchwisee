# Deploy to the UAT server (AWS test server)

Every push to the `aws-deploy` branch builds the app on GitHub and restarts it on the EC2 test server. This is the **UAT** environment: a temporary free-tier setup where changes are checked before they go to production. Production is the `prod` branch on the Hostinger VPS, see [deploy-prod.md](deploy-prod.md). The workflow is `.github/workflows/deploy-aws.yml`.

The Caddy address comes from `SITE_ADDRESS` in the server's `.env`; this server leaves it out, so `43-204-236-34.sslip.io` (the default in `Caddyfile` and `docker-compose.aws.yml`) is used.

## What it does

1. Builds the backend and frontend Docker images on a GitHub runner (the 1 GB server never compiles anything).
2. Opens port 22 of the security group to the runner's address only, for this run.
3. Copies `docker-compose.yml`, `docker-compose.aws.yml` and `Caddyfile`, and the two images, to `~/fletchwise` on the server. The server's `.env` is never touched and no app secret is in GitHub.
4. Loads the images, runs `docker compose up -d --no-build`, and waits until `/api/health` answers (up to 2 minutes). A failed check prints the last backend log lines and fails the run.
5. Closes port 22 again, also when a step failed or the run was cancelled.

Database migrations run by themselves when the backend starts (`Workers__Enabled=true`). The tests run on pull requests into `dev` (`tests.yml`), so merge `dev` into `aws-deploy` only after that.

## What to add in GitHub

Repository **Settings > Secrets and variables > Actions** (you need admin rights on the repository).

**Secrets** (tab *Secrets*, "New repository secret"):

| Name | Value |
|---|---|
| `EC2_SSH_KEY` | The whole private key file, including the `-----BEGIN` and `-----END` lines. In PowerShell: `Get-Content $env:USERPROFILE\.ssh\fletchwise-test.pem -Raw \| Set-Clipboard`, then paste |
| `AWS_ACCESS_KEY_ID` | Access key id of the deploy IAM user (below) |
| `AWS_SECRET_ACCESS_KEY` | Its secret access key |

**Variables** (tab *Variables*, "New repository variable"). None of these is secret:

| Name | Value |
|---|---|
| `EC2_HOST` | `43.204.236.34` (the instance's public IP; change it if the instance is stopped and started) |
| `EC2_USER` | `ubuntu` |
| `EC2_SECURITY_GROUP_ID` | `sg-08fc7e8cb4fe0c447` |
| `AWS_REGION` | `ap-south-1` |
| `GOOGLE_CLIENT_ID` | The same id as `Google__ClientId` in the server's `.env` |
| `PAYMENT_LINK_PRO`, `PAYMENT_LINK_PREMIUM` | Hosted payment pages (`https://` only) that the Upgrade buttons open. Default to the two Razorpay payment links in the workflow, so they are only needed to change them. Built into the page |
| `RESUME_ENABLED`, `BRANDFETCH_CLIENT_ID`, `BUSINESS_NAME`, `BUSINESS_EMAIL`, `BUSINESS_PHONE`, `BUSINESS_ADDRESS` | Optional. Same as `VITE_RESUME_ENABLED` (default `false`), `Brandfetch__ClientId` and `Business__*`. They are built into the page, so set the ones that are in the server's `.env` or the next deploy drops them |

The Vite values are built into the page at build time, which is why they are variables here and not read from the server.

## The deploy IAM user

Create a separate IAM user for GitHub, never the one you use yourself.

1. AWS console > IAM > Users > Create user, name `fletchwise-github-deploy`, no console access.
2. Add permissions > Create inline policy > JSON:

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Effect": "Allow",
      "Action": [
        "ec2:AuthorizeSecurityGroupIngress",
        "ec2:RevokeSecurityGroupIngress"
      ],
      "Resource": "arn:aws:ec2:ap-south-1:916002432366:security-group/sg-08fc7e8cb4fe0c447"
    }
  ]
}
```

3. Security credentials > Create access key > "Application running outside AWS". Put the two values in the secrets above.

It can only open and close ports on that one security group. It cannot start, stop or read anything else.

## Running it

- **Push** to `aws-deploy`: the run starts by itself. Watch it under the repository's **Actions** tab.
- **By hand:** the *Run workflow* button appears in the Actions tab once the workflow file is on the default branch (`dev`). Until then, push to `aws-deploy`.
- A first run takes about 8 minutes. Later runs reuse the build cache and take about 3 to 5.

## Things to know

- **One run at a time.** A second push waits for the first.
- **Port 22 stays closed.** If a run dies without closing it (for example GitHub cancelled the runner), remove the leftover `/32` rule in the security group.
- **The runner's address.** The workflow opens SSH to the address `checkip.amazonaws.com` reports. If a run times out at the SSH step, GitHub's SSH and web addresses differ; open an issue rather than opening port 22 to everyone.
- **GitHub minutes.** Public repositories are free. Private ones on the free plan get 2,000 minutes a month, shared with `tests.yml`.
- **A bad commit goes live.** There is no manual approval. Roll back by pushing the previous commit to `aws-deploy`.
- **Teardown.** When the test is over: delete the secrets and variables, delete the IAM user `fletchwise-github-deploy` and its access key, then terminate the instance and delete the security group and key pair.
