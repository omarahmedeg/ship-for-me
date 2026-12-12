# ADR-0001: Microservices, one database per service

Status: accepted

## Context
The product has distinct domains with different change rates and risk profiles: identity, KYC, listings, negotiation, orders, money, chat, fraud. Money and identity need tight isolation and audit; chat and notifications need independent scaling.

## Decision
One ASP.NET project per bounded context, each with its own PostgreSQL database and migrations, fronted by a YARP gateway. Services share only `BuildingBlocks` (hosting, auth, persistence, messaging) and the `Contracts` assembly (event and DTO types).

## Consequences
- (+) Payments and Identity can be locked down, scaled, and audited independently; a Chat incident cannot corrupt ledgers.
- (+) Teams can own services end to end.
- (−) Cross-service reads need read models fed by events; data is **eventually consistent** (for example the profile appears about 4 s after registration, Matching learns about a new trip moments after Trips stores it). The UI and the e2e script retry for this.
- (−) More operational surface (14 databases, 15 deployables). Mitigated by one Dockerfile, generated Kubernetes manifests, and identical service defaults.
- Services are single-project (no MediatR/CQRS layering) to keep each one small and readable.
