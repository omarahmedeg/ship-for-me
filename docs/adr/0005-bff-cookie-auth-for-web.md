# ADR-0005: Backend-for-frontend with httpOnly cookies

Status: accepted

## Context
Storing JWTs in `localStorage` exposes them to any XSS. The product handles identity documents and money.

## Decision
The Next.js apps are a BFF. Login stores the access and refresh tokens in **httpOnly, SameSite=Lax, Secure** cookies (`sfm_at`/`sfm_rt`; the admin console uses `sfm_admin_*`). The browser calls `/api/v1/*` on the Next server, which attaches the bearer and forwards to the gateway. Tokens are refreshed in the Next proxy; a rotated refresh token is written back on the same response. Realtime uses a short-lived token from `/api/auth/ws-token`.

## Consequences
- (+) Page JavaScript cannot read tokens; the CSP allows scripts only from the app itself and Stripe, and cookies are SameSite=Lax.
- (+) The staff console re-checks roles at the proxy and again at each service.
- (−) Refresh single-flight is per Node process: two replicas can race one refresh. Refresh-token reuse detection in Identity treats the loser as a possible replay, so users may occasionally be asked to sign in again; sticky sessions or a Redis lock in the proxy would remove this.
- (−) JWTs are HS256 with one shared signing key (simple, fast); moving to asymmetric keys with JWKS is the path if third parties ever need to verify tokens.
