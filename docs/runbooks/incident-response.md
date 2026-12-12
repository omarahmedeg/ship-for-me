# Incident response

## Severity
- **SEV1**: money moved incorrectly, data exposure, site down. Page everyone, status page, start a timeline.
- **SEV2**: a core flow broken for some users (cannot pay, cannot upload, cannot chat). Page on-call.
- **SEV3**: degraded or cosmetic. Ticket.

## First 15 minutes
1. Name an incident lead and a scribe; open a channel; write timestamps as you go.
2. Stop the bleeding before diagnosing: roll back the last release, scale the faulty service to 0, or block the abuser (see operations runbook).
3. Preserve evidence: do not delete pods or logs; export Seq/Jaeger queries and the relevant audit log range.
4. Communicate: customers (status page), staff, and for SEV1 data/money issues the legal/compliance owner.

## Specific playbooks

**Suspected account or staff compromise**: block the user (signs out sessions), rotate the JWT signing key if a token or key may have leaked, review the audit log for the account's actions (role changes, payout reveals, refunds), reset credentials, enforce 2FA.

**Wrong money movement**: set affected orders `OnHold` (console → Orders → Hold) to freeze releases, pause payout approvals, export the ledger for the orders (`/admin/payments/{orderId}/ledger`), reconcile against Stripe, fix with compensating ledger entries (never edit rows), and record the reason in the audit log.

**Stripe outage**: checkouts fail with provider errors; orders stay `AwaitingPayment` and the 24 h window may expire. Extend by letting requesters retry; staff can cancel/recreate if needed. Webhooks replay from the Stripe dashboard after recovery.

**Data exposure (KYC files, personal data)**: revoke presigned URLs by rotating storage keys, make the bucket private, identify scope via storage access logs, notify the data-protection owner; regulatory notification windows (e.g. 72 h under GDPR) start at awareness.

**Broker or database loss**: the outbox/inbox design makes recovery replay-safe. Restore, start services, watch the `_error` queues and outbox lag drain, run `node scripts/e2e-flow.mjs` against a staging copy before reopening traffic if the restore was partial.

## After
Blameless post-mortem within 5 working days: timeline, impact, root cause, what detected it, what slowed us down, action items with owners and dates. Add a regression test (e2e or unit) for every code-caused incident.
