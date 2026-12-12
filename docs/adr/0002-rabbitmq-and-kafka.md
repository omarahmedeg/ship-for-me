# ADR-0002: RabbitMQ for events and commands, Kafka for streams

Status: accepted

## Context
Two different messaging needs exist: reliable delivery of domain events between services (with retries, dead-lettering, per-consumer queues), and high-volume, replayable signal streams (fraud signals, audit trail) where several consumers read the same history.

## Decision
- **RabbitMQ via MassTransit** carries domain events and commands, with EF **outbox/inbox** in every service.
- **Kafka** carries fraud signals and the audit stream. Fraud and AdminBff consume them with retry and dead-letter topics.
- **Redis** is used for caching, rate limiting, distributed locks, the token denylist, the SignalR backplane and shared Data Protection keys. It is not a message bus.

## Consequences
- (+) Business workflows get queue semantics; analytics-style consumers can replay.
- (−) Two brokers to run. Kafka is only needed for Fraud and AdminBff; `Kafka__Enabled=false` turns streaming off, but then the Fraud service produces no alerts.
- Handlers must be idempotent (inbox guarantees it for RabbitMQ; Kafka consumers key on signal ids).
