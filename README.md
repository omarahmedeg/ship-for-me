# Ship For Me

A peer-to-peer luggage-delivery marketplace. **Travelers** with spare luggage space meet **requesters** who want an item bought or carried from abroad. One account can do both, the way Upwork accounts can hire and freelance. The platform holds the money in escrow, releases it when the requester confirms the handover, and keeps a small commission.

- **Backend**: .NET 10 microservices (14 services + YARP gateway), PostgreSQL per service, RabbitMQ (commands/events, outbox) + Kafka (fraud/audit streams), Redis, Stripe.
- **Frontend**: Next.js 16 / React 19 / Tailwind 4. Customer app (English + Arabic with RTL) and a staff console.
- **Ops**: Docker, Kubernetes (Kustomize), GitHub Actions, OpenTelemetry, Prometheus/Grafana/Jaeger/Seq.

![Ship For Me system design](docs/images/architecture.jpg)

**Actual design (same as the diagram):**

| Path | What happens |
| --- | --- |
| **Sync HTTP** | Next.js web/admin → **YARP gateway** → one of the 14 services |
| **Realtime** | Browser SignalR → gateway → Chat / Notifications (Redis backplane) |
| **RabbitMQ** | Main async bus: domain events/commands via MassTransit + outbox/inbox |
| **Kafka** | Replayable streams (orders/payments/… → Fraud; OpenSearch indexer is optional/deferred) |
| **Redis** | Cache, rate limits, locks, token denylist, Data Protection keys, SignalR |
| **PostgreSQL** | One database per service (no shared DB reads) |
| **S3 / MinIO** | Media uploads (KYC, receipts, chat files) |

Compact Mermaid of the same design:

```mermaid
flowchart LR
  subgraph Clients
    Web[Next.js Web]
    Admin[Next.js Admin]
  end

  GW[YARP API Gateway]

  subgraph Domain
    Id[Identity]
    Pr[Profiles/KYC]
    Tr[Trips]
    Rq[Requests]
    Mt[Matching/Offers]
    Or[Orders]
    Pay[Payments/Escrow]
    Ch[Chat]
    Rv[Reviews]
    Ds[Disputes]
    Nt[Notifications]
    Md[Media]
    Fr[Fraud/Risk]
    Ab[Admin BFF]
  end

  RMQ{{RabbitMQ<br/>domain events}}
  KF{{Kafka<br/>fraud/audit streams}}
  RD[(Redis)]
  PG[(PostgreSQL ×14)]
  S3[(S3 / MinIO)]

  Web --> GW
  Admin --> GW
  Web -.->|SignalR| GW
  GW --> Domain

  Domain <--> RMQ
  Or & Pay & Ch --> KF
  KF --> Fr
  Domain --> RD
  GW --> RD
  Domain --> PG
  Md --> S3
```

More detail: [architecture](docs/architecture.md), [decision records](docs/adr), [threat model](docs/security/threat-model.md), [runbooks](docs/runbooks), [production checklist](docs/production-checklist.md).

## Run it locally

Prerequisites: Docker, .NET SDK 10, Node 22, pnpm 11 (`corepack enable`).

```powershell
# 1. Infrastructure + all services + gateway (first run builds images; see "Faster rebuilds" below)
docker compose -f deploy/docker-compose/docker-compose.yml up -d --build

# 2. Frontends
pnpm install
pnpm dev                      # web on :3000, admin on :3001
```

| What | Where |
| --- | --- |
| Web app | http://localhost:3000 |
| Staff console | http://localhost:3001 (`admin@shipforme.local` / `Admin#12345!`, **dev only**) |
| API (gateway) | http://localhost:5100/api/v1 |
| Mail catcher | http://localhost:18025 |
| RabbitMQ / MinIO / Seq | :15674 / :19001 / :15341 |

In Development the payment provider is a fake: checkout completes instantly via `POST /payments/orders/{id}/fake-confirm`, so the whole lifecycle can be exercised without Stripe. Set `PAYMENTS_PROVIDER=stripe` and the `STRIPE_*` variables ([.env.example](.env.example)) to use real Stripe test mode.

Optional profiles: `--profile observability` (Prometheus, Grafana :3030, Jaeger :16686, OTel collector) and `--profile scan` (ClamAV for uploads).

**Faster rebuilds** on a dev machine: `pwsh scripts/publish-all.ps1` publishes every service once, then add `-f deploy/docker-compose/docker-compose.prebuilt.yml` to build images from `artifacts/publish`.

## Test it

| Layer | Command | Needs |
| --- | --- | --- |
| .NET unit tests (121) | `dotnet test --project tests/ShipForMe.UnitTests` | nothing |
| Web/admin unit tests | `pnpm test` | nothing |
| Types, i18n parity | `pnpm typecheck` · `node scripts/check-i18n.mjs` | nothing |
| **Full lifecycle over the API** | `node scripts/e2e-flow.mjs` | compose stack |
| Admin console smoke | `node scripts/smoke-admin.mjs` | stack + admin on :3101 |
| Web smoke | `node scripts/smoke-web.mjs` | stack + web on :3100 |
| Browser tests | `pnpm --filter @shipforme/e2e install:browsers && pnpm e2e` | stack + both apps |
| Load tests | `k6 run tests/load/browse.js` | stack, k6 |

`scripts/e2e-flow.mjs` registers two users, verifies their email via the mail catcher, uploads KYC documents, has staff approve them, then runs trip → request → offer → counter-offer → accept → checkout → purchase receipt → in transit → handover code → completion → wallet credit → payout → mutual reviews, and a second order that ends in a dispute refunded by staff. It asserts the money math (traveler receives item price + reward − 10% commission of the reward).

Run the built apps the way production does: `node apps/web/.next/standalone/apps/web/server.js` (the `output: "standalone"` build; `next start` only warns).

## Repository layout

```
src/
  BuildingBlocks/   shared hosting, auth, persistence (EF + outbox/inbox), messaging, Redis, contracts
  Gateway/          YARP edge: routing, rate limiting, JWT validation, SignalR proxy
  Services/<name>/  one ASP.NET project per bounded context (own database, own migrations)
apps/web            customer Next.js app          apps/admin   staff console
packages/ui         design system                 packages/api-client  generated types + BFF helpers
deploy/             docker-compose, k8s (Kustomize)
tests/              unit tests, k6 load tests     e2e/   Playwright
scripts/            smoke/e2e scripts, i18n check, OpenAPI → TypeScript
docs/               architecture, ADRs, runbooks, threat model
```

## Money and trust rules (the short version)

- Buyer pays **item price + reward + service fee** (5% of item+reward, clamped to 1–50 in the order currency) up front; funds are held until delivery is confirmed.
- Traveler commission is **10% of the reward**; the item price is reimbursed in full.
- Payment window 24 h. After the traveler marks **Delivered** (handover code verified) the requester has 72 h to confirm or dispute, then it auto-completes. Disputes: 72 h response window; staff resolve as release, refund, or split.
- Travelers and requesters must pass **KYC** before posting. Contact details are masked in chat, and prohibited items are rejected at request time. The fraud service scores signals (devices, IPs, payout velocity, chat patterns) and raises alerts for staff; staff can block by IP or device.

## Deploying

See [deploy/k8s/README.md](deploy/k8s/README.md). In short: CI builds and scans 17 images, runs database migration Jobs, then rolls out with automatic rollback; production deploys are tag-triggered behind an approval.

**Free demo hosting:** [docs/deploy-free-oracle.md](docs/deploy-free-oracle.md) walks through running the whole stack on one Oracle Cloud Always Free ARM VM with k3s, Let's Encrypt and a free DuckDNS domain.
