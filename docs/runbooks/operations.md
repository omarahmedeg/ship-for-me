# Operations runbook

Namespace `shipforme` (staging: `shipforme-staging`). Every workload has the label `app.kubernetes.io/part-of=shipforme`.

## First checks for any alert

```bash
kubectl -n shipforme get pods -l app.kubernetes.io/part-of=shipforme        # CrashLoop / NotReady?
kubectl -n shipforme logs deploy/<svc> --tail=200                            # or search Seq by @tr (trace id) from the user's error
kubectl -n shipforme get hpa                                                 # saturated at max?
```
Every API error body carries a `traceId`; paste it into Jaeger/Seq to see the whole request across services.

## Deploy and roll back

- Normal: merge to `main` (staging) then tag `vX.Y.Z` (production, needs approval). The workflow migrates, rolls out, and auto-undoes a failed rollout.
- Manual rollback: `kubectl -n shipforme rollout undo deploy/<svc>`. Database migrations are backward compatible by policy, so rolling code back is safe. If a migration itself is the problem, write a corrective forward migration; do not hand-edit production schemas.
- Emergency stop of a feature: scale the service to 0 (`kubectl scale deploy/<svc> --replicas=0`). The gateway returns 502/503 for that prefix, other features keep working; events queue in RabbitMQ and drain when it returns.

## Symptoms and fixes

| Symptom | Likely cause | Action |
| --- | --- | --- |
| Users cannot register, profile page 404 for more than ~30 s | Profiles consumer behind (RabbitMQ) | Check queue `profiles` depth in the RabbitMQ UI; check Profiles logs for poison messages (DLQ `_error` queue) |
| Offers say "request not found" right after creating a request | Matching read model lag | Wait a few seconds; persistent lag means Matching is not consuming (see above) |
| Orders stuck in `AwaitingPayment` after paying | Stripe webhook not arriving | Stripe dashboard → Webhooks → resend; verify `Payments__Stripe__WebhookSecret`; check `/api/v1/webhooks/stripe` is reachable (ingress, no WAF block) |
| Orders not auto-completing | Timer worker not running or lock stuck | Payments/Orders pods ready? Redis reachable? The lock expires on its own; restart Orders to force a new owner |
| Uploads stay "Pending" forever | ClamAV unreachable and `AllowNoScanner=false` | Restore ClamAV; files scan on retry |
| Uploads fail in the browser with a CORS or SSL error | Bucket CORS missing, or `Storage__PublicUrl` has the wrong scheme/host | Fix bucket CORS to the web origin; the presigned host must be browser-reachable |
| Verification/reset emails say "invalid token" after a deploy | Data Protection key ring lost (Redis flushed) | Restore Redis from backup; if gone, users must request new links. Encrypted payout destinations and handover codes written under lost keys are unrecoverable, so protect Redis |
| 429 for legitimate users | Gateway rate rules | Adjust `Gateway:Rules` (ConfigMap) rather than disabling |
| Fraud alerts stopped | Kafka down or `Kafka__Enabled=false` | Fix Kafka; consumers resume from committed offsets |

## Routine tasks

- **Process payouts**: staff console → Payouts. `ReviewRequired` items need a second look (high risk score). Approve, send the money outside the platform, then mark paid with the reference. Destinations are encrypted; revealing one is audited.
- **KYC queue**: console → KYC; approve/reject with reason. Check SLA in `slo.md`.
- **Disputes**: console → Disputes; overdue (past response window) filter; resolve with release / refund / split. Refunds execute through Stripe and the ledger together.
- **Block an abuser**: console → Fraud → blocklist (`ip` or `device`), and block the user in Users. Blocking signs out all sessions.
- **Rotate the JWT signing key**: update `jwt-signing-key`, restart everything together. All sessions end. Do this immediately after any suspected leak.
- **Rotate Stripe webhook secret**: create a second endpoint in Stripe, deploy the new secret, delete the old endpoint.
- **Add a staff member**: Users → open the user → set role. Staff must enable 2FA (policy, not yet enforced in code).

## Backups and restore

- PostgreSQL: managed PITR; test a restore **quarterly** into a scratch instance and run `scripts/e2e-flow.mjs`-style checks against it.
- Redis: AOF/replication; includes the Data Protection key ring (`shipforme:dataprotection-keys`). Back it up separately.
- S3: versioning on; KYC bucket lifecycle per your retention policy.
- Kafka/RabbitMQ: treat as rebuildable. RabbitMQ in-flight events are protected by the outbox: after a broker loss, unpublished outbox rows are re-sent automatically.
