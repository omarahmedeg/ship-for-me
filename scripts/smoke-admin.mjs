#!/usr/bin/env node
// Signs in to the admin console with the seeded admin and requests every page.
//   ADMIN=http://localhost:3101 node scripts/smoke-admin.mjs
const ADMIN = process.env.ADMIN ?? "http://localhost:3101";
const email = process.env.ADMIN_EMAIL ?? "admin@shipforme.local";
const password = process.env.ADMIN_PASSWORD ?? "Admin#12345!";
const jar = new Map();
let failures = 0;
const absorb = (res) => { for (const c of res.headers.getSetCookie?.() ?? []) { const [p] = c.split(";"); const i = p.indexOf("="); const v = p.slice(i + 1); if (v === "" || /max-age=0/i.test(c)) jar.delete(p.slice(0, i)); else jar.set(p.slice(0, i), v); } };
const call = async (path, init = {}) => { const r = await fetch(`${ADMIN}${path}`, { redirect: "manual", ...init, headers: { cookie: [...jar].map(([k, v]) => `${k}=${v}`).join("; "), ...(init.headers ?? {}) } }); absorb(r); return r; };
const check = (name, ok, extra = "") => { console.log(`${ok ? "PASS" : "FAIL"} ${name}${extra ? " - " + extra : ""}`); if (!ok) failures++; };

let r = await call("/");
check("anonymous is redirected to login", r.status === 307 && (r.headers.get("location") ?? "").includes("/login"), `${r.status}`);

r = await call("/api/auth/login", { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify({ email, password }) });
check("admin login", r.ok, `${r.status}`);

const pages = ["/", "/kyc", "/kyc?status=Approved", "/disputes", "/disputes?overdue=true", "/fraud", "/fraud?status=all&severity=High", "/moderation", "/moderation?tab=reviews", "/orders", "/orders?status=Funded", "/listings", "/listings?tab=requests", "/users", "/users?search=admin&status=active", "/payouts", "/payouts?status=all", "/finance", "/system", "/audit"];
for (const p of pages) {
  r = await call(p);
  const html = r.status === 200 ? await r.text() : "";
  const bad = /Application error|id="__next_error__"|data-dgst=/.test(html);
  check(`GET ${p}`, r.status === 200 && !bad, `${r.status}${bad ? " (error marker)" : ""}`);
}

// Detail pages, using whatever data exists (run scripts/e2e-flow.mjs first to create some).
for (const [list, page] of [["admin/orders", "orders"], ["admin/disputes", "disputes"], ["admin/kyc?status=Approved", "kyc"], ["admin/users", "users"], ["admin/payments", "finance"], ["admin/payouts?status=all", "payouts"]]) {
  const lr = await call(`/api/v1/${list}${list.includes("?") ? "&" : "?"}pageSize=1`);
  const body = lr.ok ? await lr.json().catch(() => null) : null;
  const id = (body?.items ?? [])[0]?.id ?? (body?.items ?? [])[0]?.orderId;
  if (!id) { console.log(`SKIP ${page} detail (no data: ${lr.status})`); continue; }
  if (page === "finance" || page === "payouts") continue; // no detail page; list queried above
  r = await call(`/${page}/${id}`);
  const html = r.status === 200 ? await r.text() : "";
  check(`GET /${page}/${id}`, r.status === 200 && !/Application error|id="__next_error__"|data-dgst=/.test(html), `${r.status}`);
}

// A normal member must not be able to sign in to the console.
const jar2 = new Map(jar); jar.clear();
r = await call("/api/auth/login", { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify({ email: "nobody@example.com", password: "Wrong-Passw0rd" }) });
check("bad credentials rejected", r.status >= 400 && r.status < 500, `${r.status}`);
void jar2;

console.log(failures ? `\n${failures} check(s) failed` : "\nall checks passed");
process.exit(failures ? 1 : 0);
