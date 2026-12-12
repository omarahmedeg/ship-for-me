# Load tests (k6)

Run against a staging-like stack, never production. Install k6 (https://k6.io/docs/get-started/installation/).

| Script | What it covers | Pass criteria |
| --- | --- | --- |
| `browse.js` | public listings and detail views (the bulk of traffic) | error rate < 1%, p95 list < 400 ms, p95 detail < 300 ms |
| `auth-and-write.js` | login and trip creation at 20 req/s | error rate < 2%, p95 login < 800 ms, p95 write < 600 ms |

`auth-and-write.js` needs `users.json` with `[{ "email": "...", "password": "..." }]` for accounts that are email-verified and
KYC-approved. `scripts/e2e-flow.mjs` shows how to create such accounts through the API (register, verify via the mail catcher,
upload KYC files, approve as staff).

Rate limiting is part of what is being tested: some `429` responses under write load are expected and counted as success.
Run `browse.js` first to find the knee, then size replicas and HPA limits in `deploy/k8s/base` from the result.
