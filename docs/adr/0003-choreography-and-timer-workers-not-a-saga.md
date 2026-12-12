# ADR-0003: Choreography plus DB timer workers instead of a saga engine

Status: accepted

## Context
The order lifecycle spans Orders, Payments, Disputes, Notifications and Fraud, with deadlines: payment window (24 h), auto-confirm (72 h after delivery), dispute response (72 h).

## Decision
Orders owns the state machine and publishes events; Payments reacts by moving money; Disputes publishes resolutions that Orders and Payments consume. Deadlines are stored on the order row and enforced by a worker that polls for due rows under a Redis distributed lock, so any replica can run it and a missed tick only delays, never skips, a transition.

## Consequences
- (+) Fewer moving parts than a saga orchestrator; every transition is a single transaction plus an outbox event.
- (+) Deadlines survive restarts and deploys because they live in PostgreSQL.
- (−) The end-to-end flow is implicit in event handlers. `docs/architecture.md` has the state diagram and `scripts/e2e-flow.mjs` exercises the full path, which is the guard against drift.
- Revisit if compensation logic gets more branches than the current refund/release/split.
