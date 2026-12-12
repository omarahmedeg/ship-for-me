#!/usr/bin/env node
// Logs in through the web BFF (needs a verified user) and prints the status of every GET endpoint the pages use.
const WEB = process.env.WEB ?? "http://localhost:3100";
const MAILPIT = process.env.MAILPIT ?? "http://localhost:18025";
const email = `probe+${Date.now()}@example.com`;
const password = "Pr0be-Test-Passw0rd";
const jar = new Map();
const absorb = (res) => { for (const c of res.headers.getSetCookie?.() ?? []) { const [p] = c.split(";"); const i = p.indexOf("="); jar.set(p.slice(0, i), p.slice(i + 1)); } };
const call = async (path, init = {}) => { const r = await fetch(`${WEB}${path}`, { redirect: "manual", ...init, headers: { cookie: [...jar].map(([k, v]) => `${k}=${v}`).join("; "), "content-type": "application/json", "idempotency-key": crypto.randomUUID(), ...(init.headers ?? {}) } }); absorb(r); return r; };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

await call("/api/v1/auth/register", { method: "POST", body: JSON.stringify({ email, password, fullName: "Probe User", phone: null, locale: "en" }) });
for (let i = 0; i < 20; i++) {
  await sleep(1000);
  const list = await (await fetch(`${MAILPIT}/api/v1/messages?limit=100`)).json();
  const msg = list.messages?.find((m) => m.Subject === "Confirm your email" && m.To?.some((t) => t.Address === email));
  if (msg) {
    const full = await (await fetch(`${MAILPIT}/api/v1/message/${msg.ID}`)).json();
    const q = new URLSearchParams(full.Text.match(/verify-email\?[^\s]+/)[0].split("?")[1]);
    await call("/api/v1/auth/verify-email", { method: "POST", body: JSON.stringify({ userId: q.get("userId"), token: q.get("token") }) });
    break;
  }
}
await call("/api/auth/login", { method: "POST", body: JSON.stringify({ email, password }) });
await sleep(4000);

const paths = (process.argv.slice(2).length ? process.argv.slice(2) : [
  "account/me", "profiles/me", "kyc/me", "account/sessions", "notifications/preferences", "profiles/me/blocks", "notifications", "notifications/unread-count",
  "orders/mine?pageSize=30", "offers/mine?status=Pending&pageSize=30", "trips/mine", "requests/mine", "wallet", "wallet/transactions?page=1&pageSize=15", "payouts/mine?pageSize=10",
  "disputes/mine?page=1&pageSize=12", "chat/conversations", "trips?pageSize=3", "requests?pageSize=3",
]);
for (const p of paths) {
  const r = await call(`/api/v1/${p}`);
  const body = r.ok ? "" : (await r.text()).slice(0, 160);
  console.log(`${r.status} ${p} ${body}`);
}
