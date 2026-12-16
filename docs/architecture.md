# Architecture

![Ship For Me system design](images/architecture.jpg)

The diagram matches the running design: **Next.js → YARP gateway → services**, with **RabbitMQ** for domain events, **Kafka** for fraud/audit streams, **Redis** for cache/limits/locks/SignalR, **Postgres per service**, and **S3/MinIO** for media.

## Services

| Service | Owns | Notable behavior |
| --- | --- | --- |
| **Gateway** (YARP) | routing, rate limits, IP/device block list | `/api/v1/{service}/…` to services, `/hubs/chat` and `/hubs/notifications` for SignalR. Block list is mirrored from Fraud into Redis; Redis outage fails open. |
| **Identity** | accounts, credentials, roles, sessions | ASP.NET Core Identity password hashing (PBKDF2), email verification, 2FA (TOTP + recovery codes), refresh-token rotation with reuse detection, HS256 JWT (15 min), role = `user`/`support`/`moderator`/`admin`. |
| **Profiles** | profiles, KYC, trust score, blocks | KYC submission with private documents (hashed document number), staff approve/reject, `KycVerified` flag fanned out by event. |
| **Trips** | traveler trips and capacity | Requires KYC; prohibited-items acknowledgement; capacity reservation. |
| **Requests** | requester item requests | Prohibited-keyword screening, categories, public listing with caching. |
| **Matching** | offers and matches | Keeps a read model of trips/requests (fed by events); negotiation (offer, counter, accept, reject, withdraw) with turn tracking and expiry. Accept creates the order. |
| **Orders** | order lifecycle | State machine, handover code (encrypted at rest, constant-time comparison, failed attempts raise fraud signals), timers (payment window, auto-confirm, dispute window) in a DB-backed worker guarded by a distributed lock. |
| **Payments** | payments, ledger, wallets, payouts | Stripe (PaymentIntent, webhooks) behind `IPaymentProvider`; double-entry ledger; escrow hold/release/refund/split; manual payout approval with risk review; encrypted payout destinations. |
| **Notifications** | in-app, email, push | Event-driven; templates in English/Arabic; SignalR push; browser Web Push (VAPID). |
| **Media** | files | Presigned direct uploads to S3/MinIO, magic-byte check, ClamAV scan, private files via short-lived signed URLs and per-user grants. |
| **Reviews** | ratings | One review per party per order, aggregate summaries, moderation. |
| **Disputes** | dispute cases | Evidence, threaded messages (staff-internal notes), resolution (release / refund / split) published as events for Orders and Payments. |
| **Chat** | conversations | SignalR with Redis backplane; contact-information masking; blocked-user enforcement; attachment endpoint exists. |
| **Fraud** | signals, alerts, block list | Consumes domain events from Kafka, rule engine produces scored alerts for staff; blocks by `ip` or `device`. |
| **AdminBff** | staff aggregation | Dashboard, audit log, system health, queue management for the console; separate `Staff`/`Admin` policies. |

Each service has its own PostgreSQL database and EF Core migrations. No service reads another's database.

## Communication

- **Synchronous**: browser → web BFF → gateway → service (REST). Service-to-service calls are avoided; where a service needs another's data it keeps a read model built from events.
- **Asynchronous (RabbitMQ via MassTransit)**: domain events and commands. Every service uses the **transactional outbox** (events are written in the same DB transaction as the state change) and **inbox** (idempotent consumers), so a crash can neither lose nor double-apply an event.
- **Streams (Kafka)**: high-volume, replayable feeds: fraud signals and audit trail. Fraud and AdminBff consume them; consumers use retry + dead-letter topics.
- **Orchestration style**: choreography plus timer workers rather than a central saga (see ADR-0003).

### Order lifecycle

```mermaid
stateDiagram-v2
  [*] --> AwaitingPayment: offer accepted
  AwaitingPayment --> Funded: payment succeeded
  AwaitingPayment --> Cancelled: 24h payment window expires / cancel
  Funded --> ItemPurchased: traveler uploads receipt
  ItemPurchased --> InTransit: traveler marks in transit
  InTransit --> Delivered: handover code verified
  Delivered --> Completed: requester confirms / 72h auto-confirm
  Funded --> Cancelled
  InTransit --> Disputed
  Delivered --> Disputed
  Disputed --> Completed: release to traveler
  Disputed --> Refunded: refund requester
  Disputed --> Completed: split
  Funded --> OnHold: staff hold
  OnHold --> Funded: release hold
```

Money moves only in Payments, in response to events. Completing an order credits the traveler wallet with **item price + reward − commission**; refunds go back through the payment provider.

## Edge and clients

The Next.js apps are a **backend-for-frontend**: sign-in sets httpOnly cookies, the browser calls `/api/v1/*` on the Next server which attaches the bearer token and forwards to the gateway. JavaScript never sees a token. Refresh happens in the proxy (single-flight per process). SignalR connects to the gateway with a short-lived token from `/api/auth/ws-token`. The staff console uses the same pattern with separate cookies and a role check at the proxy and again at the services.

## Cross-cutting

- **Auth**: JWT validated in every service; policies `Staff` (admin/support/moderator) and `Admin`. Token denylist in Redis for revoked sessions.
- **Idempotency**: mutating endpoints accept `Idempotency-Key`; consumers are idempotent through the inbox.
- **Observability**: OpenTelemetry traces/metrics (OTLP), Serilog to Seq, `/health/live` and `/health/ready` per service, Prometheus scrape annotations.
- **Data protection**: ASP.NET Data Protection keys shared via Redis; payout destinations and handover codes encrypted; KYC files private.
- **Resilience**: HTTP clients with timeouts/retries, outbox retry, DLQs, Redis fail-open on non-critical paths, PDBs and rolling updates in Kubernetes.

## Search

Listings use PostgreSQL (indexed filters and `ILIKE` text matching) behind an `ISearchService` abstraction. OpenSearch was deliberately deferred (ADR-0004) and can be swapped in without touching callers when data volume or ranking needs justify it.
