# Service level objectives

Starting targets; tighten after a month of real traffic. Error-budget policy: if a 30-day budget is exhausted, feature work pauses until reliability work lands.

| SLI | Objective | Measured by |
| --- | --- | --- |
| Gateway availability (non-5xx of non-4xx-client-error requests) | 99.9% / 30 d | ingress + gateway metrics |
| Read latency: listings p95 | < 400 ms | `tests/load/browse.js`, gateway histogram |
| Detail views p95 | < 300 ms | same |
| Write latency (create trip/request, offers) p95 | < 600 ms | `tests/load/auth-and-write.js` |
| Checkout creation p95 | < 1.5 s (Stripe-bound) | Payments histogram |
| Event propagation (outbox commit → consumer applied) p99 | < 10 s | outbox lag + queue depth |
| Payment → order `Funded` p99 | < 30 s after Stripe confirms | Orders/Payments traces |
| KYC review turnaround | 90% within 24 h | AdminBff queue age |
| Payout review turnaround | 90% within 2 business days | payouts `Requested` age |
| Dispute first staff response | within 24 h | disputes `Open` age |

## Alerts to configure

- Gateway 5xx ratio > 2% for 5 min (page); p95 above objective for 15 min (ticket)
- Any pod `CrashLoopBackOff` > 5 min; HPA at max for 15 min
- RabbitMQ: any `_error` queue non-empty (ticket), main queue depth growing for 10 min (page); outbox oldest unsent age > 2 min (page)
- Kafka consumer lag for Fraud > 5 min
- Payments: webhook failures, refund failures, ledger imbalance check (debits ≠ credits) → page immediately
- Orders overdue for auto-confirm > 1 h past due
- Postgres connections > 80%, replication lag, disk > 80%
- Redis memory > 80% (policy is `noeviction`; running out stops rate limiting and tokens)
- Certificate expiry < 14 days
