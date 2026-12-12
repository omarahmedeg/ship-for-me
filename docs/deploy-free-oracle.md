# Free deployment on Oracle Cloud (Always Free)

Runs the **whole platform** (14 services, gateway, web, admin, PostgreSQL, Redis, RabbitMQ, Kafka, object storage) on one free ARM VM with Kubernetes (k3s) and free HTTPS certificates. It is a real deployment of the same manifests used for production, sized for a demo or a small pilot.

| Free resource | Used for |
| --- | --- |
| Oracle Cloud Always Free **Ampere A1** VM (Always Free tenancies: 2 cores, 12 GB RAM since June 2026; 200 GB disk) | k3s and everything inside it |
| GitHub (public repo) + GitHub Actions + GitHub Container Registry | building and hosting the images |
| DuckDNS (free subdomain) | the domain name |
| Let's Encrypt via cert-manager | HTTPS certificates |

What is different from production (`deploy/k8s/overlays/production`): one replica each, dependencies run in the cluster instead of managed services, email is caught by Mailpit unless you add an SMTP relay, payments use the **fake provider** unless you add Stripe test keys, no ClamAV (uploads are not virus-scanned), no backups. Do not take real money or real KYC documents on it.

Budget about 90 minutes the first time, most of it waiting.

---

## 1. Put the code on GitHub

1. Create a **public** repository (public repositories get free Actions minutes and free public images).
2. Push this project to it (`git init`, `git add .`, `git commit`, `git remote add origin ...`, `git push -u origin main`).

## 2. Create the VM

1. Sign up at <https://www.oracle.com/cloud/free/> (a card is needed for identity checks; Always Free resources are not charged).
2. **Compute > Instances > Create instance**
   - Image: **Ubuntu 24.04** (aarch64)
   - Shape: **VM.Standard.A1.Flex**, 2 OCPU, 12 GB memory (Oracle cut the free allowance from 4/24 in June 2026; an instance above 2/12 on an Always Free account is stopped)
   - Networking: create a new VCN with a public subnet and **assign a public IPv4 address**
   - Add your SSH public key (or let Oracle generate one and download it)
   - Boot volume: 100 GB
3. If the region says "out of capacity", retry later or in another availability domain; this is common for free A1 shapes.
4. Open the ports: **Networking > Virtual Cloud Networks > your VCN > Security Lists > Default > Add Ingress Rules**: source `0.0.0.0/0`, TCP, destination ports `80` and `443`.
5. Note the **public IP**, for example `129.146.10.20`.

## 3. Get a free domain name

1. Go to <https://www.duckdns.org>, sign in, create a subdomain, for example `shipforme` (giving `shipforme.duckdns.org`) and set its IP to the VM's public IP.
2. That single name also covers `app.`, `api.`, `admin.` and `files.` in front of it (DuckDNS resolves any prefix to the same IP). Check from your computer:

   ```bash
   nslookup app.shipforme.duckdns.org
   ```

Your **base domain** is `shipforme.duckdns.org` in the rest of this guide. (`sslip.io` also works without signing up, `129-146-10-20.sslip.io`, but Let's Encrypt limits how many certificates can be issued for it per week, so DuckDNS is more reliable.)

## 4. Build the images (GitHub Actions)

The web apps contain the public URLs at build time, so build after you know the domain.

1. In the repository: **Actions > Build images (free deployment) > Run workflow**, enter the base domain (`shipforme.duckdns.org`).
2. Wait for all 17 jobs to finish (about 15 to 25 minutes). Images are published to `ghcr.io/<your-user>/shipforme-<name>`.
3. Make the images public so the VM can pull them without a login: GitHub profile > **Packages** > each `shipforme-*` package > **Package settings > Change visibility > Public**. (17 packages. Alternatively create a pull secret, but public is simplest for a demo.)

Re-run the workflow whenever you change the code or the domain.

## 5. Prepare the VM

```bash
ssh ubuntu@<public-ip>
git clone https://github.com/<your-user>/<your-repo>.git ship-for-me
cd ship-for-me
sudo ACME_EMAIL=you@example.com bash deploy/free/install-vm.sh
```

This installs k3s (Kubernetes + Traefik ingress), opens ports 80 and 443 in the VM firewall, installs cert-manager and creates the Let's Encrypt issuer. It takes about 5 minutes.

## 6. Deploy

```bash
cd ~/ship-for-me
DOMAIN=shipforme.duckdns.org OWNER=<your-github-user> bash deploy/free/deploy.sh
```

The script, in order:

1. creates random secrets (database password, JWT key, VAPID keys for push, storage keys) and saves the first admin login in `~/shipforme-credentials.txt`; existing secrets are never overwritten,
2. starts PostgreSQL (all 14 databases), Redis (with persistence), RabbitMQ, Kafka and the object store,
3. runs one migration Job per database,
4. starts every service and waits until each is healthy.

First run: 10 to 20 minutes (image pulls). Updates later take a few minutes.

## 7. First sign-in

1. Wait for the certificates: `kubectl -n shipforme get certificate` (all `READY=True`, usually 1 to 3 minutes).
2. Open `https://app.<domain>` (the website) and `https://admin.<domain>` (staff console).
3. Sign in to the console with the email and password in `~/shipforme-credentials.txt`. Staff accounts **must** have two-factor authentication, so you are taken to **Security** first: scan the QR code with an authenticator app, enter the code, **save the recovery codes**, then you are signed in again with full access.
4. Change the seeded password and delete it from the secret afterwards:

   ```bash
   kubectl -n shipforme patch secret shipforme-secrets --type=json \
     -p='[{"op":"remove","path":"/data/seed-admin-email"},{"op":"remove","path":"/data/seed-admin-password"}]'
   shred -u ~/shipforme-credentials.txt
   ```

## 8. Everyday operations

| Task | Command |
| --- | --- |
| See everything | `kubectl -n shipforme get pods` |
| Logs of a service | `kubectl -n shipforme logs deploy/orders --tail=100 -f` |
| Read the emails the app "sent" | `kubectl -n shipforme port-forward svc/mailpit 8025:8025` then open <http://localhost:8025> via an SSH tunnel: `ssh -L 8025:localhost:8025 ubuntu@<ip>` |
| Deploy new code | run the **Build images** workflow, then on the VM `git pull && DOMAIN=... OWNER=... bash deploy/free/deploy.sh` |
| Restart one service | `kubectl -n shipforme rollout restart deploy/chat` |
| Resource use | `kubectl top nodes` / `kubectl top pods -n shipforme` |

### Back up the data (do this before experimenting)

Data lives on the VM disk (k3s local-path volumes). A simple nightly dump of every database:

```bash
kubectl -n shipforme exec statefulset/postgres -- pg_dumpall -U postgres | gzip > ~/backup-$(date +%F).sql.gz
```

Copy it somewhere else (for example Oracle Object Storage, which is also in the free tier). Also back up the Redis volume, because it holds the Data Protection keys that decrypt payout destinations and validate email tokens.

## 9. Optional upgrades (all free tiers)

**Real email** (so confirmation and reset emails reach inboxes): create a free account at Brevo (300 emails/day) or Resend, then

```bash
kubectl -n shipforme patch configmap shipforme-config --type merge -p '{"data":{"Email__Host":"smtp-relay.brevo.com","Email__Port":"587","Email__UseTls":"true","Email__FromAddress":"no-reply@your-verified-domain","Identity__RequireConfirmedEmail":"true"}}'
kubectl -n shipforme patch secret shipforme-secrets --type merge -p '{"stringData":{"smtp-username":"<login>","smtp-password":"<key>"}}'
kubectl -n shipforme rollout restart deploy/identity deploy/notifications
```

**Stripe in test mode** (real card form, test money): put your test keys in the secret and switch the provider.

```bash
kubectl -n shipforme patch secret shipforme-secrets --type merge -p '{"stringData":{"stripe-secret-key":"sk_test_...","stripe-publishable-key":"pk_test_...","stripe-webhook-secret":"whsec_..."}}'
kubectl -n shipforme patch configmap shipforme-config --type merge -p '{"data":{"Payments__Provider":"stripe"}}'
kubectl -n shipforme rollout restart deploy/payments
```

Add a webhook endpoint in the Stripe dashboard: `https://api.<domain>/api/v1/webhooks/stripe`.

**Push notifications** work out of the box over HTTPS (browser Web Push with the VAPID keys the deploy script generated). Users switch it on in **Settings > Notifications**.

## 10. Troubleshooting

| Symptom | Likely cause and fix |
| --- | --- |
| Browser says the site cannot be reached | Port 80/443 not open in the Oracle security list or the VM firewall (re-run `install-vm.sh`), or the DuckDNS IP is wrong. |
| Certificate stays `READY=False` | DNS not pointing to the VM yet, or port 80 blocked. `kubectl -n shipforme describe certificate web-tls` and `kubectl -n shipforme get challenges`. |
| Pods `ImagePullBackOff` | The `ghcr.io/<user>/shipforme-*` packages are still private, or `OWNER` was typed with different spelling. |
| A service `CrashLoopBackOff` | `kubectl -n shipforme logs deploy/<name> --previous`. Usually a migration that did not finish: re-run `deploy.sh`. |
| Uploads fail in the browser | `files.<domain>` certificate not ready, or the images were built for a different domain than `DOMAIN`. Re-run the build workflow with the right domain. |
| Out of memory | `kubectl top pods -n shipforme`; the stack's memory requests add up to roughly 6-7 GB, so 12 GB should fit but has not been measured on the 2/12 shape; if it is tight, stop Kafka and the admin console. On a 4 GB VM (for example Hetzner) it does not fit; see the alternatives below. |
| Locked out of the console | Use a recovery code. If lost, reset 2FA in the identity database: `kubectl -n shipforme exec -it statefulset/postgres -- psql -U postgres shipforme_identity -c "UPDATE \"AspNetUsers\" SET \"TwoFactorEnabled\"=false WHERE \"Email\"='you@example.com'"`. |

## 11. Going to real production later

Use `deploy/k8s/overlays/production` on a managed Kubernetes cluster with managed PostgreSQL, Redis, RabbitMQ, Kafka and S3, Stripe live keys, ClamAV, and the checklist in [production-checklist.md](production-checklist.md). The images and manifests are the same ones you just ran.
