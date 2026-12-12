#!/usr/bin/env node
/**
 * Verifies staff two-factor enforcement end to end (run against a stack started with Security__RequireStaffTwoFactor=true):
 *   1. a staff account without 2FA can sign in but every staff endpoint answers 403,
 *   2. after enabling 2FA and refreshing the session the same endpoints work,
 *   3. the next sign-in demands the one-time code.
 *
 *   ADMIN_EMAIL=... ADMIN_PASSWORD=... API=http://localhost:5100/api/v1 node scripts/smoke-staff-2fa.mjs
 */
import { createHmac } from "node:crypto";

const API = process.env.API ?? "http://localhost:5100/api/v1";
const email = process.env.ADMIN_EMAIL ?? "admin@shipforme.local";
const password = process.env.ADMIN_PASSWORD ?? "Admin#12345!";

let failed = 0;
const check = (name, ok, detail = "") => { console.log(`${ok ? "PASS" : "FAIL"} ${name}${detail ? ` - ${detail}` : ""}`); if (!ok) failed++; return ok; };

function base32Decode(s) {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  let bits = "";
  for (const c of s.replace(/[\s=]/g, "").toUpperCase()) bits += alphabet.indexOf(c).toString(2).padStart(5, "0");
  const bytes = [];
  for (let i = 0; i + 8 <= bits.length; i += 8) bytes.push(parseInt(bits.slice(i, i + 8), 2));
  return Buffer.from(bytes);
}
function totp(secret, step = Math.floor(Date.now() / 30000)) {
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(step));
  const h = createHmac("sha1", base32Decode(secret)).update(counter).digest();
  const o = h[h.length - 1] & 15;
  return String(((h.readUInt32BE(o) & 0x7fffffff) % 1_000_000)).padStart(6, "0");
}

async function call(token, method, path, body) {
  const r = await fetch(`${API}/${path}`, { method, headers: { "content-type": "application/json", ...(token ? { authorization: `Bearer ${token}` } : {}) }, body: body ? JSON.stringify(body) : undefined });
  const text = await r.text();
  let data; try { data = text ? JSON.parse(text) : null; } catch { data = text; }
  return { status: r.status, ok: r.ok, data };
}

const claims = (jwt) => JSON.parse(Buffer.from(jwt.split(".")[1], "base64url").toString());

const login = await call(null, "POST", "auth/login", { email, password });
if (!check("staff sign-in without 2FA works", login.ok && !!login.data?.accessToken, String(login.status))) process.exit(1);
let token = login.data.accessToken;
check("token says two-factor is off", claims(token).tfa === "0", claims(token).tfa);

const blocked = await call(token, "GET", "admin/kyc?status=Pending&pageSize=1");
check("staff endpoint refused before 2FA", blocked.status === 403, String(blocked.status));

const setup = await call(token, "POST", "account/2fa/setup");
if (!check("2FA setup is allowed for a staff account without 2FA", setup.ok, String(setup.status))) process.exit(1);
const enable = await call(token, "POST", "account/2fa/enable", { code: totp(setup.data.sharedKey) });
if (!check("2FA enabled", enable.ok, String(enable.status))) process.exit(1);

const refreshed = await call(null, "POST", "auth/refresh", { refreshToken: login.data.refreshToken });
check("session refresh works", refreshed.ok && !!refreshed.data?.accessToken, String(refreshed.status));
token = refreshed.data?.accessToken ?? token;
check("token says two-factor is on", claims(token).tfa === "1", claims(token).tfa);

const allowed = await call(token, "GET", "admin/kyc?status=Pending&pageSize=1");
check("staff endpoint works after 2FA", allowed.ok, String(allowed.status));

const again = await call(null, "POST", "auth/login", { email, password });
check("next sign-in demands the code", again.ok && again.data?.requiresTwoFactor === true, JSON.stringify({ s: again.status, r: again.data?.requiresTwoFactor }));
let withCode;
for (const step of [0, 1]) {
  withCode = await call(null, "POST", "auth/login", { email, password, twoFactorCode: totp(setup.data.sharedKey, Math.floor(Date.now() / 30000) + step) });
  if (withCode.ok && withCode.data?.accessToken) break;
}
check("sign-in with the code works", withCode.ok && !!withCode.data?.accessToken, String(withCode.status));

console.log(`\nrecovery codes (save them if you ran this against a real account): ${(enable.data?.recoveryCodes ?? []).length} issued`);
if (failed) { console.error(`${failed} check(s) failed`); process.exit(1); }
console.log("all checks passed");
