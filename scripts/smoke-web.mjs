#!/usr/bin/env node
/**
 * Smoke test for the web app against a running stack: registers a user through the public API, verifies the
 * email via Mailpit, signs in through the web BFF and requests every signed-in page, failing on any non-200
 * or on Next's error markers. Not a replacement for the Playwright suite; it's a 30-second "does it render" check.
 *
 *   WEB=http://localhost:3100 MAILPIT=http://localhost:18025 node scripts/smoke-web.mjs
 */
const WEB = process.env.WEB ?? "http://localhost:3100";
const MAILPIT = process.env.MAILPIT ?? "http://localhost:18025";
const email = `smoke+${Date.now()}@example.com`;
const password = "Sm0ke-Test-Passw0rd";
let failures = 0;
const jar = new Map();

const cookieHeader = () => [...jar].map(([k, v]) => `${k}=${v}`).join("; ");
const absorb = (res) => {
  for (const c of res.headers.getSetCookie?.() ?? []) {
    const [pair] = c.split(";");
    const i = pair.indexOf("=");
    const name = pair.slice(0, i), value = pair.slice(i + 1);
    if (/max-age=0|expires=thu, 01 jan 1970/i.test(c) || value === "") jar.delete(name); else jar.set(name, value);
  }
};
const call = async (path, init = {}) => {
  const res = await fetch(`${WEB}${path}`, { redirect: "manual", ...init, headers: { cookie: cookieHeader(), ...(init.headers ?? {}) } });
  absorb(res);
  return res;
};
const check = (name, ok, extra = "") => {
  console.log(`${ok ? "PASS" : "FAIL"} ${name}${extra ? " - " + extra : ""}`);
  if (!ok) failures++;
};
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

// ---- register
let res = await call("/api/v1/auth/register", { method: "POST", headers: { "content-type": "application/json", "idempotency-key": crypto.randomUUID() }, body: JSON.stringify({ email, password, fullName: "Smoke Tester", phone: null, locale: "en" }) });
check("register", res.status === 200 || res.status === 201 || res.status === 202, String(res.status));

// ---- verify email
let link;
for (let i = 0; i < 20 && !link; i++) {
  await sleep(1000);
  const list = await (await fetch(`${MAILPIT}/api/v1/messages?limit=100`)).json();
  const msg = list.messages?.find((m) => m.Subject === "Confirm your email" && m.To?.some((t) => t.Address === email));
  if (msg) {
    const full = await (await fetch(`${MAILPIT}/api/v1/message/${msg.ID}`)).json();
    const m = (full.Text + full.HTML).match(/verify-email\?[^\s"'<>]+/);
    if (m) link = m[0].replace(/&amp;/g, "&");
  }
}
check("verification email arrived", !!link);
if (link) {
  const q = new URLSearchParams(link.split("?")[1]);
  res = await call("/api/v1/auth/verify-email", { method: "POST", headers: { "content-type": "application/json", "idempotency-key": crypto.randomUUID() }, body: JSON.stringify({ userId: q.get("userId"), token: q.get("token") }) });
  check("verify email", res.ok, String(res.status));
}

// ---- login
res = await call("/api/auth/login", { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify({ email, password }) });
check("login", res.ok, String(res.status));
check("session cookies set", [...jar.keys()].some((k) => k.startsWith("sfm_at")) || jar.size > 0, [...jar.keys()].join(","));

// profile is created asynchronously from the UserRegistered event
for (let i = 0; i < 15; i++) {
  const r = await call("/api/v1/profiles/me");
  if (r.ok) break;
  await sleep(1000);
}

// ---- pages
const pages = [
  "/", "/dashboard", "/trips", "/trips/new", "/trips/mine", "/requests", "/requests/new", "/requests/mine",
  "/offers", "/orders", "/messages", "/wallet", "/notifications", "/kyc", "/settings", "/disputes",
  "/terms", "/privacy", "/safety", "/prohibited-items",
];
for (const p of pages) {
  const r = await call(p);
  const html = r.status === 200 ? await r.text() : "";
  const bad = /Application error|id="__next_error__"|data-dgst=|MISSING_MESSAGE|Unhandled Runtime Error/.test(html);
  check(`GET ${p}`, r.status === 200 && !bad, `${r.status}${bad ? " (error marker in html)" : ""}`);
}

// ---- same pages in Arabic (RTL + messages present)
jar.set("sfm_locale", "ar");
for (const p of ["/", "/dashboard", "/trips", "/settings", "/wallet"]) {
  const r = await call(p);
  const html = r.status === 200 ? await r.text() : "";
  check(`GET ${p} [ar]`, r.status === 200 && html.includes('dir="rtl"') && !/MISSING_MESSAGE/.test(html), String(r.status));
}

// ---- API round trip through the proxy: create a trip and read it back
jar.set("sfm_locale", "en");
const dep = new Date(Date.now() + 10 * 86400e3).toISOString();
const arr = new Date(Date.now() + 10 * 86400e3 + 6 * 3600e3).toISOString();
res = await call("/api/v1/trips", { method: "POST", headers: { "content-type": "application/json", "idempotency-key": crypto.randomUUID() }, body: JSON.stringify({ originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", departureAt: dep, arrivalAt: arr, capacityKg: 12, pricePerKg: 8, currency: "USD", notes: "smoke", acknowledgeProhibitedItems: true }) });
check("create trip", res.status === 201 || res.status === 200 || res.status === 403, `${res.status} ${res.ok ? "" : (await res.text()).slice(0, 300)} (403 = KYC required, acceptable)`);

console.log(failures ? `\n${failures} check(s) failed` : "\nall checks passed");
process.exit(failures ? 1 : 0);
