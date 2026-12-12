#!/usr/bin/env node
/**
 * Full marketplace lifecycle against a running stack (Development: fake payment provider, Mailpit, MinIO):
 * register + verify two users, KYC (upload, submit, staff approve), trip, request, offer, counter, accept,
 * checkout, purchase, in-transit, handover, wallet, payout, reviews; plus a second order that ends in a dispute.
 *
 *   API=http://localhost:5100/api/v1 MAILPIT=http://localhost:18025 node scripts/e2e-flow.mjs
 */
const API = process.env.API ?? "http://localhost:5100/api/v1";
const MAILPIT = process.env.MAILPIT ?? "http://localhost:18025";
const ADMIN = { email: process.env.ADMIN_EMAIL ?? "admin@shipforme.local", password: process.env.ADMIN_PASSWORD ?? "Admin#12345!" };
const PASSWORD = "E2e-Test-Passw0rd!";
const run = Date.now();
let failures = 0;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const check = (name, ok, extra = "") => { console.log(`${ok ? "PASS" : "FAIL"} ${name}${extra ? " - " + extra : ""}`); if (!ok) failures++; return ok; };
const die = (msg) => { console.log(`\nABORT: ${msg}`); process.exit(1); };

async function api(actor, method, path, body, { raw } = {}) {
  const res = await fetch(`${API}/${path}`, {
    method,
    headers: { "content-type": "application/json", "idempotency-key": crypto.randomUUID(), ...(actor?.token ? { authorization: `Bearer ${actor.token}` } : {}) },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (raw) return res;
  const text = await res.text();
  let data; try { data = text ? JSON.parse(text) : null; } catch { data = text; }
  return { ok: res.ok, status: res.status, data };
}
const must = (name, r, expect) => { const ok = expect ? expect.includes(r.status) : r.ok; check(name, ok, ok ? String(r.status) : `${r.status} ${JSON.stringify(r.data).slice(0, 300)}`); if (!ok) die(`${name} failed`); return r.data; };

async function login(email, password) {
  const r = await api(null, "POST", "auth/login", { email, password });
  must(`login ${email}`, r);
  return { email, token: r.data.accessToken, id: r.data.user.id };
}

async function registerVerified(label) {
  const email = `e2e-${label}+${run}@example.com`;
  must(`register ${label}`, await api(null, "POST", "auth/register", { email, password: PASSWORD, fullName: `E2E ${label}`, phone: null, locale: "en" }), [200, 201, 202]);
  let link;
  for (let i = 0; i < 25 && !link; i++) {
    await sleep(1000);
    const list = await (await fetch(`${MAILPIT}/api/v1/messages?limit=200`)).json();
    const msg = list.messages?.find((m) => m.Subject === "Confirm your email" && m.To?.some((t) => t.Address === email));
    if (msg) { const full = await (await fetch(`${MAILPIT}/api/v1/message/${msg.ID}`)).json(); const m = (full.Text + full.HTML).match(/verify-email\?[^\s"'<>]+/); if (m) link = m[0].replace(/&amp;/g, "&"); }
  }
  if (!link) die(`no verification mail for ${label}`);
  const q = new URLSearchParams(link.split("?")[1]);
  must(`verify ${label}`, await api(null, "POST", "auth/verify-email", { userId: q.get("userId"), token: q.get("token") }));
  const actor = await login(email, PASSWORD);
  for (let i = 0; i < 20; i++) { if ((await api(actor, "GET", "profiles/me")).ok) break; await sleep(1000); }
  return actor;
}

// minimal valid files
const PNG = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==", "base64");
async function upload(actor, purpose) {
  const t = must(`upload-url ${purpose}`, await api(actor, "POST", "files/upload-url", { purpose, fileName: "x.png", contentType: "image/png", sizeBytes: PNG.length }));
  const put = await fetch(t.uploadUrl, { method: "PUT", headers: t.headers, body: PNG });
  check(`PUT ${purpose} to storage`, put.ok, String(put.status));
  must(`complete ${purpose}`, await api(actor, "POST", `files/${t.fileId}/complete`));
  for (let i = 0; i < 20; i++) { const f = await api(actor, "GET", `files/${t.fileId}`); if (f.data?.status === "Clean" || f.data?.status === "clean") break; await sleep(500); }
  return t.fileId;
}

async function kycApproved(actor, admin) {
  const front = await upload(actor, "kyc-document");
  const selfie = await upload(actor, "kyc-selfie");
  must(`submit kyc ${actor.email}`, await api(actor, "POST", "kyc", { documentType: "Passport", countryOfIssue: "EG", documentNumber: `P${run}${Math.floor(Math.random() * 1000)}`, frontFileId: front, backFileId: null, selfieFileId: selfie }));
  let id;
  for (let i = 0; i < 15 && !id; i++) {
    const list = await api(admin, "GET", "admin/kyc?status=Pending&pageSize=100");
    const items = list.data?.items ?? list.data ?? [];
    id = items.find((k) => k.userId === actor.id)?.id;
    if (!id) await sleep(1000);
  }
  if (!id) die("kyc submission not visible to staff");
  must(`approve kyc ${actor.email}`, await api(admin, "POST", `admin/kyc/${id}/approve`));
}

// Matching keeps its own copy of trips/requests (fed by events), so the first call can race the projection.
async function retry404(fn) { let r; for (let i = 0; i < 15; i++) { r = await fn(); if (r.status !== 404) break; await sleep(1000); } return r; }

const when = (days, hours = 0) => new Date(Date.now() + days * 86400e3 + hours * 3600e3).toISOString();

async function happyPath(traveler, requester) {
  const trip = must("create trip", await api(traveler, "POST", "trips", { originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", departureAt: when(10), arrivalAt: when(10, 5), capacityKg: 20, pricePerKg: 8, currency: "USD", notes: "e2e", acknowledgeProhibitedItems: true }));
  const request = must("create request", await api(requester, "POST", "requests", { title: "Running shoes", description: "Size 43, black", category: "clothing", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", itemUrl: null, itemPrice: 100, weightKg: 1.5, offeredReward: 20, currency: "USD", neededBy: when(20), imageFileIds: [] }));
  const offer = must("traveler offers", await retry404(() => api(traveler, "POST", "offers", { tripId: trip.id, requestId: request.id, reward: 25, message: "Happy to help" })));
  const countered = must("requester counters", await api(requester, "POST", `offers/${offer.id}/counter`, { reward: 22, message: "Can you do 22?" }));
  void countered;
  must("traveler accepts counter", await api(traveler, "POST", `offers/${offer.id}/accept`));

  // Chat attachments: a private file is shared with the peer, sent with a message, and only the two of them can open it.
  let conv;
  for (let i = 0; i < 20 && !conv; i++) {
    conv = ((await api(requester, "GET", "chat/conversations")).data ?? []).find((c) => c.offerId === offer.id);
    if (!conv) await sleep(1000);
  }
  if (check("conversation exists for the offer", !!conv)) {
    const fileId = await upload(requester, "chat-attachment");
    const stranger = await api(traveler, "GET", `files/${fileId}/download-url`);
    check("peer cannot open the file before it is shared", stranger.status === 404, String(stranger.status));
    must("share attachment with peer", await api(requester, "POST", `files/${fileId}/share`, { userIds: [conv.peerId] }));
    const msg = must("send message with attachment", await api(requester, "POST", `chat/conversations/${conv.id}/messages`, { body: "here is a photo", fileIds: [fileId] }));
    check("message carries the attachment", (msg.fileIds ?? []).includes(fileId), JSON.stringify(msg.fileIds));
    const dl = await api(traveler, "GET", `files/${fileId}/download-url`);
    check("peer opens the attachment", dl.ok && !!dl.data?.url, String(dl.status));
  }

  let order;
  for (let i = 0; i < 20 && !order; i++) {
    const list = await api(requester, "GET", "orders/mine");
    order = (list.data?.items ?? list.data ?? []).find((o) => o.requestId === request.id || o.request?.id === request.id);
    if (!order) await sleep(1000);
  }
  if (!check("order created from accepted offer", !!order)) die("no order");
  check("order awaiting payment", order.status === "AwaitingPayment", order.status);

  const quote = await api(requester, "GET", `payments/quote?itemPrice=100&reward=22&currency=USD`);
  check("quote", quote.ok, quote.ok ? JSON.stringify(quote.data) : String(quote.status));

  let ck;
  for (let i = 0; i < 15; i++) { const r = await api(requester, "POST", `payments/orders/${order.id}/checkout`); if (r.ok) { ck = r.data; break; } await sleep(1000); }
  if (!check("checkout (fake provider)", !!ck && ck.provider !== undefined, ck?.provider)) die("checkout failed");
  must("fake-confirm payment", await api(requester, "POST", `payments/orders/${order.id}/fake-confirm`));
  await waitStatus(requester, order.id, "Funded");

  const receipt = await upload(traveler, "dispute-evidence");
  must("mark purchased", await api(traveler, "POST", `orders/${order.id}/purchased`, { receiptFileId: receipt, note: "Bought" }));
  await waitStatus(requester, order.id, "ItemPurchased");
  must("mark in transit", await api(traveler, "POST", `orders/${order.id}/in-transit`, { note: "Flying" }));
  await waitStatus(requester, order.id, "InTransit");

  const code = must("requester sees handover code", await api(requester, "GET", `orders/${order.id}/handover-code`));
  const wrong = await api(traveler, "POST", `orders/${order.id}/verify-handover`, { code: "000000" });
  check("wrong handover code rejected", wrong.status >= 400 && wrong.status < 500, String(wrong.status));
  must("traveler verifies code", await api(traveler, "POST", `orders/${order.id}/verify-handover`, { code: code.code ?? code }));
  const done = await waitStatus(requester, order.id, "Completed", ["Delivered"]);
  if (done !== "Completed") must("requester confirms receipt", await api(requester, "POST", `orders/${order.id}/confirm`));
  await waitStatus(requester, order.id, "Completed");

  // money: traveler should now hold funds
  let balance = 0;
  for (let i = 0; i < 20 && balance <= 0; i++) {
    const w = await api(traveler, "GET", "wallet");
    balance = Number(w.data?.balances?.find((b) => b.currency === "USD")?.available ?? 0);
    if (balance <= 0) await sleep(1000);
  }
  check("traveler wallet credited (item price 100 + reward 22 less 10% commission = 119.80)", Math.abs(balance - 119.8) < 0.01, String(balance));
  const pay = await api(traveler, "POST", "payouts", { amount: 10, currency: "USD", method: "paypal", destination: "e2e@example.com" });
  check("payout requested", pay.ok, pay.ok ? String(pay.status) : JSON.stringify(pay.data).slice(0, 200));

  must("requester reviews traveler", await api(requester, "POST", "reviews", { orderId: order.id, rating: 5, comment: "Great" }));
  must("traveler reviews requester", await api(traveler, "POST", "reviews", { orderId: order.id, rating: 4, comment: "Nice" }));
  const dup = await api(requester, "POST", "reviews", { orderId: order.id, rating: 1, comment: "again" });
  check("duplicate review rejected", dup.status >= 400 && dup.status < 500, String(dup.status));
  for (let i = 0; i < 10; i++) { const s = await api(requester, "GET", `reviews/users/${traveler.id}/summary`); if (Number(s.data?.count ?? s.data?.ratingCount ?? 0) > 0) { check("traveler review summary updated", true, JSON.stringify(s.data)); break; } if (i === 9) check("traveler review summary updated", false, JSON.stringify(s.data)); await sleep(1000); }

  // Avatar upload, public profile without a session, and the Web Push configuration endpoint.
  const avatar = await upload(traveler, "avatar");
  const mine = await api(traveler, "GET", "profiles/me");
  const current = mine.data?.profile ?? {};
  must("set avatar", await api(traveler, "PUT", "profiles/me", { bio: current.bio ?? null, country: current.country ?? null, city: current.city ?? null, languages: current.languages ?? [], avatarFileId: avatar }));
  const back = await api(traveler, "GET", "profiles/me");
  check("avatar saved on the profile", back.data?.profile?.avatarFileId === avatar, String(back.data?.profile?.avatarFileId));
  const anon = await fetch(`${API}/profiles/public/${traveler.id}`);
  const anonBody = await anon.json().catch(() => ({}));
  check("public profile readable without login", anon.status === 200, String(anon.status));
  check("public profile hides the surname and avatar", /^\S+( \S\.)?$/.test(anonBody.fullName ?? "") && !anonBody.avatarFileId, JSON.stringify({ n: anonBody.fullName, a: anonBody.avatarFileId }));
  const push = await api(traveler, "GET", "notifications/push/config");
  check("push config endpoint answers", push.ok && typeof push.data?.publicKey === "string", String(push.status));
  return { trip };
}

async function waitStatus(actor, orderId, want, alsoOk = []) {
  let st;
  for (let i = 0; i < 30; i++) {
    st = (await api(actor, "GET", `orders/${orderId}`)).data?.order?.status;
    if (st === want || alsoOk.includes(st)) break;
    await sleep(1000);
  }
  check(`order is ${want}`, st === want || alsoOk.includes(st), st);
  if (!(st === want || alsoOk.includes(st))) die(`order stuck in ${st}`);
  return st;
}

async function disputePath(traveler, requester, admin) {
  const trip = must("trip #2", await api(traveler, "POST", "trips", { originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", departureAt: when(12), arrivalAt: when(12, 5), capacityKg: 10, pricePerKg: 8, currency: "USD", notes: "e2e dispute", acknowledgeProhibitedItems: true }));
  const request = must("request #2", await api(requester, "POST", "requests", { title: "Book bundle", description: "Three books", category: "books", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", itemPrice: 40, weightKg: 1, offeredReward: 15, currency: "USD", neededBy: when(25), imageFileIds: [] }));
  const offer = must("offer #2", await retry404(() => api(traveler, "POST", "offers", { tripId: trip.id, requestId: request.id, reward: 15, message: null })));
  must("accept #2", await api(requester, "POST", `offers/${offer.id}/accept`));
  let order;
  for (let i = 0; i < 20 && !order; i++) { const l = await api(requester, "GET", "orders/mine"); order = (l.data?.items ?? l.data ?? []).find((o) => o.requestId === request.id || o.request?.id === request.id); if (!order) await sleep(1000); }
  if (!order) die("no order #2");
  for (let i = 0; i < 15; i++) { if ((await api(requester, "POST", `payments/orders/${order.id}/checkout`)).ok) break; await sleep(1000); }
  must("fake-confirm #2", await api(requester, "POST", `payments/orders/${order.id}/fake-confirm`));
  await waitStatus(requester, order.id, "Funded");
  must("purchased #2", await api(traveler, "POST", `orders/${order.id}/purchased`, { receiptFileId: await upload(traveler, "dispute-evidence"), note: null }));
  await waitStatus(requester, order.id, "ItemPurchased");
  must("in transit #2", await api(traveler, "POST", `orders/${order.id}/in-transit`, { note: null }));
  await waitStatus(requester, order.id, "InTransit");

  const d = must("requester opens dispute", await api(requester, "POST", "disputes", { orderId: order.id, reason: "item_not_received", description: "The traveler never handed over the books in Cairo.", fileIds: [] }));
  await waitStatus(requester, order.id, "Disputed");
  must("traveler replies", await api(traveler, "POST", `disputes/${d.id}/messages`, { body: "I tried to meet but they did not show up." }));
  must("staff resolves: refund requester", await api(admin, "POST", `admin/disputes/${d.id}/resolve`, { resolution: "RefundRequester", note: "No handover proof.", refundAmount: null }));
  await waitStatus(requester, order.id, "Refunded");
}

// ------------------------------------------------------------------------------------------------
const admin = await login(ADMIN.email, ADMIN.password);
const traveler = await registerVerified("traveler");
const requester = await registerVerified("requester");

const noKyc = await api(traveler, "POST", "trips", { originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", departureAt: when(10), capacityKg: 5, pricePerKg: 8, currency: "USD", acknowledgeProhibitedItems: true });
check("trip creation blocked before KYC", noKyc.status === 403 || noKyc.status === 400 || noKyc.status === 409, String(noKyc.status));

await kycApproved(traveler, admin);
await kycApproved(requester, admin);
// KYC verified flag propagates through events
for (let i = 0; i < 15; i++) { const r = await api(traveler, "POST", "trips", { originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", departureAt: when(5), capacityKg: 1, pricePerKg: 8, currency: "USD", acknowledgeProhibitedItems: true }); if (r.ok) { await api(traveler, "POST", `trips/${r.data.id}/cancel`); break; } await sleep(1000); if (i === 14) die("KYC flag never propagated to trips"); }

await happyPath(traveler, requester);
if (process.env.WRITE_USERS) (await import('node:fs')).writeFileSync(process.env.WRITE_USERS, JSON.stringify({ requester: requester.email, traveler: traveler.email, password: PASSWORD }));
await disputePath(traveler, requester, admin);

// Render the detail pages in the web app for the data we just created (set WEB=http://localhost:3100 to enable).
if (process.env.WEB) {
  const jar = new Map();
  const absorb = (res) => { for (const c of res.headers.getSetCookie?.() ?? []) { const [p] = c.split(";"); const i = p.indexOf("="); const v = p.slice(i + 1); if (v === "") jar.delete(p.slice(0, i)); else jar.set(p.slice(0, i), v); } };
  const web = async (path, init = {}) => { const r = await fetch(`${process.env.WEB}${path}`, { redirect: "manual", ...init, headers: { cookie: [...jar].map(([k, v]) => `${k}=${v}`).join("; "), ...(init.headers ?? {}) } }); absorb(r); return r; };
  const l = await web("/api/auth/login", { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify({ email: requester.email, password: PASSWORD }) });
  check("web login (requester)", l.ok, String(l.status));
  const first = async (path) => { const r = await api(requester, "GET", path); const items = r.data?.items ?? r.data ?? []; return Array.isArray(items) ? items[0] : undefined; };
  const targets = [];
  const order = await first("orders/mine"); if (order) targets.push(`/orders/${order.id}`);
  const offer = await first("offers/mine"); if (offer) targets.push(`/offers/${offer.id}`);
  const dispute = await first("disputes/mine"); if (dispute) targets.push(`/disputes/${dispute.id}`);
  const myRequest = await first("requests/mine"); if (myRequest) targets.push(`/requests/${myRequest.id}`);
  const trip = await first("trips"); if (trip) targets.push(`/trips/${trip.id}`);
  targets.push(`/u/${traveler.id}`, "/orders", "/wallet", "/offers", "/disputes", "/dashboard", "/notifications", "/messages");
  for (const p of targets) {
    const r = await web(p);
    const html = r.status === 200 ? await r.text() : "";
    check(`web GET ${p}`, r.status === 200 && !/Application error|id="__next_error__"|data-dgst=|MISSING_MESSAGE/.test(html), String(r.status));
  }
}

const audit = await api(admin, "GET", "admin/audit?pageSize=5");
check("audit log readable by admin", audit.ok, String(audit.status));
console.log(failures ? `\n${failures} check(s) failed` : "\nall checks passed");
process.exit(failures ? 1 : 0);
