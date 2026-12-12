# Threat model (STRIDE, by asset)

Scope: the marketplace as deployed with `deploy/k8s`. Assumes managed PostgreSQL/Redis/RabbitMQ/Kafka/S3 inside a private network.

## Assets
1. Customer money (escrow balances, wallets, payouts)
2. Identity documents and selfies (KYC), personal data
3. Account sessions and staff credentials
4. Marketplace integrity (fake listings, scams, off-platform deals)

## Trust boundaries
Internet → ingress → {web, admin, gateway} → services → data stores. Browser ↔ Stripe (card data never touches our servers). Browser ↔ S3 (presigned PUT/GET only).

## Threats and mitigations

| # | Threat | Mitigation in this codebase | Residual / to do |
| --- | --- | --- | --- |
| 1 | **Account takeover** via credential stuffing | Per-IP limits on `/auth/*`, lockout, optional TOTP 2FA, refresh-token rotation with reuse detection, token denylist on logout/role change, fraud signals on new devices | Enforce 2FA for staff (policy not yet mandatory); add breached-password check |
| 2 | **Token theft** (XSS) | httpOnly cookies, strict CSP, no tokens in JS | Keep `unsafe-inline` scripts under review (Next requires it without nonces) |
| 3 | **Privilege escalation** to staff | Role claim checked at the console proxy and every service (`Staff`/`Admin` policies); role changes audited and sign out other sessions | Require two-person approval for granting `admin` |
| 4 | **IDOR** on orders, files, disputes | Every query scoped by the caller's id; file access through per-user grants; staff-only endpoints under `/admin` | Add automated authorization tests per endpoint (e2e covers happy paths only) |
| 5 | **Payment fraud**: fake purchase, card testing, chargebacks | Escrow until handover; receipt required to mark purchased; Stripe Radar; fraud rules on velocity/new accounts; checkout refused above risk score 90 | Tune thresholds with real data |
| 6 | **Handover code guessing / collusion** | 6-digit code encrypted at rest, constant-time compare, failed attempts emit fraud signals, dispute flow with evidence | Add attempt lockout per order |
| 7 | **Off-platform payments** (platform bypass) | Chat masks phone/email/links and flags attempts; commission only on in-platform completion; trust score rewards completed orders | Social-engineering outside the app is out of reach |
| 8 | **Malicious uploads** | Content-type allow-list, size caps, magic-byte validation, ClamAV scan (files unusable until clean), private bucket, `Content-Disposition` forced, direct-to-storage so no file bytes transit our services | Run ClamAV in production (`AllowNoScanner=false` keeps files pending without it) |
| 9 | **Prohibited/illegal items** | Keyword screening at request time, acknowledgement on trips, moderation queue, public list at `/prohibited-items` | Needs legal review per corridor; legal pages are drafts |
| 10 | **Webhook forgery** | Stripe signature verification with secret; endpoint exempt from rate limits only | Rotate secret on staff departures |
| 11 | **Message loss / duplication** | Transactional outbox + idempotent inbox; DLQs; DB-backed timers | Alert on DLQ depth and outbox lag |
| 12 | **Secrets exposure** | All secrets via Kubernetes Secret (external manager recommended); production refuses the fake payment provider; non-root read-only containers | Rotate JWT signing key (invalidates sessions) on a schedule; add Vault/ESO |
| 13 | **Insider abuse** (staff viewing KYC/payout data) | Destination reveal and KYC views are audited; admin console is IP-restricted at ingress | Alert on bulk access; periodic access review |
| 14 | **DoS** | Gateway limits per IP/user and per sensitive route, HPA, PDBs, request size limits at ingress | WAF/CDN in front for volumetric attacks |
| 15 | **Data Protection key loss** | Keys stored in Redis (shared across replicas) | Redis must be persistent/replicated; back up the key ring |

## Compliance notes (not legal advice)
Handling identity documents and money implies GDPR-style obligations (retention, deletion, access requests), payment-provider terms, and potentially local money-transmission and customs regulation. None of that is implemented as policy yet: define KYC document retention, a data-deletion workflow, and a legal review of the terms, privacy policy and prohibited-items list before launch.
