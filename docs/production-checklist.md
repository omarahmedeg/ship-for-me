# Production readiness checklist

The code, pipeline and manifests are in place; these are the things that **only you can do** before real users and real money.

## Must do before launch
- [ ] Want to see it live first, for free? Follow [deploy-free-oracle.md](deploy-free-oracle.md) (same manifests, one VM).
- [ ] Domains, TLS (cert-manager `letsencrypt` ClusterIssuer), DNS for web/api/admin; update `overlays/production/hosts.yaml` and the `NEXT_PUBLIC_*` repository variables (they are baked into the web image).
- [ ] Managed PostgreSQL (14 databases, TLS, PITR), Redis (persistent), RabbitMQ (TLS, quorum), Kafka (SASL/TLS), S3 bucket + CORS, ClamAV. Fill every key in `deploy/k8s/secrets.example.yaml` from your secret manager.
- [ ] **Stripe**: live keys, webhook endpoint `https://api.<domain>/api/v1/webhooks/stripe`, Radar rules, a payout/refund policy decided with finance. `Payments__Provider` must be `stripe` (production refuses the fake provider).
- [ ] Remove the seeded dev admin: create the first admin via `seed-admin-*` once, change the password, enable 2FA, delete the keys.
- [ ] Restrict the admin ingress to office/VPN ranges (`hosts.yaml`).
- [ ] **Legal**: have counsel review Terms, Privacy, Safety and Prohibited Items (current text is a draft). Define KYC document retention and deletion/export workflows. Confirm customs/shipping, money-transmission and consumer-protection rules for each corridor.
- [ ] Real email provider (SPF/DKIM/DMARC) in `Email__*`; verify deliverability of verification and reset emails.
- [ ] Payout operations: who approves, how money is actually sent (manual by default), reconciliation against Stripe balance.
- [ ] Monitoring: wire `docs/runbooks/slo.md` alerts, on-call rotation, status page.
- [ ] Run `tests/load` against staging and set replica counts and HPA bounds from the results.
- [ ] Restore test of PostgreSQL and the Redis key ring.
- [ ] CI repository settings: `production` environment with required reviewers, `KUBECONFIG_B64` secret, `PUBLIC_*` and `STAGING_*` variables, branch protection on `main` requiring the CI workflow.

## Known limitations (be honest with stakeholders)
- Web Push works for browsers (VAPID keys required: `WebPush__PublicKey` / `WebPush__PrivateKey`); there are no native iOS/Android push senders yet (FCM/APNs).
- Admin console is English only (customer web app is English and Arabic with RTL).
- Staff 2FA is enforced (`Security__RequireStaffTwoFactor`), but granting `admin` has no two-person rule.
- JWTs use a shared HS256 key; no key rotation without a global sign-out.
- Registration is eventually consistent (profile appears after a few seconds).
- Payouts are manual (staff approve and send) by default.
- Search is substring matching in PostgreSQL (OpenSearch deferred).
- The Fraud service needs Kafka; without it there are no alerts.
- Order workflow is choreography plus timers (no saga engine); see ADR-0003.
- .NET integration tests with real containers (Testcontainers) cover Identity token rotation and replay; other services are covered by unit tests and `scripts/e2e-flow.mjs` against the compose stack in CI.
