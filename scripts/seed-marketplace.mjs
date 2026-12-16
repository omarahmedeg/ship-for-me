#!/usr/bin/env node
/**
 * Seeds a running local stack with production-looking marketplace data:
 * verified members, corridor trips, item requests, open offers, and a few
 * completed orders with mutual reviews.
 *
 * Idempotent: re-running logs into existing @seed.shipforme.local accounts and
 * only creates listings when that member still has none.
 *
 *   API=http://localhost:5100/api/v1 node scripts/seed-marketplace.mjs
 *
 * Demo password for every seeded member: ShipForMe-Seed-2026!
 */
const API = process.env.API ?? "http://localhost:5100/api/v1";
const ADMIN = {
  email: process.env.ADMIN_EMAIL ?? "admin@shipforme.local",
  password: process.env.ADMIN_PASSWORD ?? "Admin#12345!",
};
const PASSWORD = "ShipForMe-Seed-2026!";
const DOMAIN = "seed.shipforme.local";

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const when = (days, hours = 0) => new Date(Date.now() + days * 86400e3 + hours * 3600e3).toISOString();
const log = (msg) => console.log(msg);
const fail = (msg) => {
  console.error(`\nABORT: ${msg}`);
  process.exit(1);
};

async function api(actor, method, path, body, { raw } = {}) {
  const res = await fetch(`${API}/${path}`, {
    method,
    headers: {
      "content-type": "application/json",
      "idempotency-key": crypto.randomUUID(),
      ...(actor?.token ? { authorization: `Bearer ${actor.token}` } : {}),
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (raw) return res;
  const text = await res.text();
  let data;
  try {
    data = text ? JSON.parse(text) : null;
  } catch {
    data = text;
  }
  return { ok: res.ok, status: res.status, data };
}

function must(name, r, expect) {
  const ok = expect ? expect.includes(r.status) : r.ok;
  if (!ok) fail(`${name}: ${r.status} ${JSON.stringify(r.data).slice(0, 400)}`);
  return r.data;
}

async function login(email, password) {
  for (let i = 0; i < 10; i++) {
    const r = await api(null, "POST", "auth/login", { email, password });
    if (r.ok) return { email, token: r.data.accessToken, id: r.data.user.id, fullName: r.data.user.fullName };
    if (r.status === 429) {
      await sleep(15_000);
      continue;
    }
    return null;
  }
  return null;
}

async function ensureMember(person) {
  const email = `${person.slug}@${DOMAIN}`;
  let actor = await login(email, PASSWORD);
  if (!actor) {
    let registered = false;
    for (let i = 0; i < 8 && !registered; i++) {
      const r = await api(null, "POST", "auth/register", {
        email,
        password: PASSWORD,
        fullName: person.fullName,
        phone: person.phone ?? null,
        locale: person.locale ?? "en",
      });
      if ([200, 201, 202].includes(r.status)) {
        registered = true;
        break;
      }
      if (r.status === 429) {
        await sleep(5000);
        continue;
      }
      // Already registered between login miss and register.
      if (r.status === 409 || r.data?.code === "email_taken") {
        registered = true;
        break;
      }
      fail(`register ${person.slug}: ${r.status} ${JSON.stringify(r.data).slice(0, 300)}`);
    }
    if (!registered) fail(`register ${person.slug}: still rate-limited`);
    await sleep(1500);
    for (let i = 0; i < 12; i++) {
      actor = await login(email, PASSWORD);
      if (actor) break;
      await sleep(2000);
    }
    if (!actor) fail(`could not log in after register: ${email}`);
  }
  await sleep(250);
  for (let i = 0; i < 20; i++) {
    if ((await api(actor, "GET", "profiles/me")).ok) break;
    await sleep(500);
  }
  must(
    `profile ${person.slug}`,
    await api(actor, "PUT", "profiles/me", {
      bio: person.bio,
      country: person.country,
      city: person.city,
      languages: person.languages,
      avatarFileId: null,
    }),
  );
  return { ...actor, slug: person.slug, person };
}

const PNG = Buffer.from(
  "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==",
  "base64",
);

async function upload(actor, purpose) {
  const t = must(
    `upload-url ${purpose}`,
    await api(actor, "POST", "files/upload-url", {
      purpose,
      fileName: `${purpose}.png`,
      contentType: "image/png",
      sizeBytes: PNG.length,
    }),
  );
  const put = await fetch(t.uploadUrl, { method: "PUT", headers: t.headers, body: PNG });
  if (!put.ok) fail(`storage PUT ${purpose}: ${put.status}`);
  must(`complete ${purpose}`, await api(actor, "POST", `files/${t.fileId}/complete`));
  for (let i = 0; i < 25; i++) {
    const f = await api(actor, "GET", `files/${t.fileId}`);
    const st = String(f.data?.status ?? "").toLowerCase();
    if (st === "clean") break;
    await sleep(400);
  }
  return t.fileId;
}

async function ensureKyc(actor, admin, country) {
  const me = await api(actor, "GET", "profiles/me");
  const status = me.data?.profile?.kycStatus;
  if (status === "Approved") return;

  if (status !== "Pending") {
    const front = await upload(actor, "kyc-document");
    const selfie = await upload(actor, "kyc-selfie");
    // Trailing id bytes — leading Guid v7 bytes are a shared timestamp and collide across quick sign-ups.
    const docNo = `P${country}${actor.id.replace(/-/g, "").slice(-12).toUpperCase()}`;
    must(
      `kyc ${actor.slug}`,
      await api(actor, "POST", "kyc", {
        documentType: "Passport",
        countryOfIssue: country,
        documentNumber: docNo,
        frontFileId: front,
        backFileId: null,
        selfieFileId: selfie,
      }),
    );
  }

  let id;
  for (let i = 0; i < 20 && !id; i++) {
    const list = await api(admin, "GET", "admin/kyc?status=Pending&pageSize=100");
    const items = list.data?.items ?? list.data ?? [];
    id = items.find((k) => k.userId === actor.id)?.id;
    if (!id) await sleep(800);
  }
  if (!id) fail(`kyc not visible for ${actor.email}`);
  must(`approve ${actor.slug}`, await api(admin, "POST", `admin/kyc/${id}/approve`));

  for (let i = 0; i < 30; i++) {
    const again = await api(actor, "GET", "profiles/me");
    if (again.data?.profile?.kycStatus === "Approved") return;
    await sleep(700);
  }
  fail(`kyc never became Approved for ${actor.email}`);
}

async function waitTripReady(actor) {
  for (let i = 0; i < 30; i++) {
    const probe = await api(actor, "POST", "trips", {
      originCountry: "GB",
      originCity: "London",
      destinationCountry: "EG",
      destinationCity: "Cairo",
      departureAt: when(3),
      capacityKg: 1,
      pricePerKg: 5,
      currency: "USD",
      notes: null,
      acknowledgeProhibitedItems: true,
    });
    if (probe.ok) {
      await api(actor, "POST", `trips/${probe.data.id}/cancel`);
      return;
    }
    await sleep(800);
  }
  fail(`trips service never accepted KYC for ${actor.email}`);
}

async function retry404(fn) {
  let r;
  for (let i = 0; i < 20; i++) {
    r = await fn();
    if (r.status !== 404) break;
    await sleep(700);
  }
  return r;
}

async function waitOrder(requester, requestId) {
  for (let i = 0; i < 25; i++) {
    const list = await api(requester, "GET", "orders/mine");
    const items = list.data?.items ?? list.data ?? [];
    const order = items.find((o) => o.requestId === requestId || o.request?.id === requestId);
    if (order) return order;
    await sleep(800);
  }
  fail(`order never appeared for request ${requestId}`);
}

async function waitStatus(actor, orderId, want, alsoOk = []) {
  let st;
  for (let i = 0; i < 40; i++) {
    st = (await api(actor, "GET", `orders/${orderId}`)).data?.order?.status;
    if (st === want || alsoOk.includes(st)) return st;
    await sleep(700);
  }
  fail(`order ${orderId} stuck in ${st}, wanted ${want}`);
}

async function completeOrder({ traveler, requester, trip, request, reward, reviews }) {
  const offer = must(
    "offer",
    await retry404(() =>
      api(traveler, "POST", "offers", {
        tripId: trip.id,
        requestId: request.id,
        reward,
        message: "I can bring this on my flight — happy to meet in Cairo after landing.",
      }),
    ),
  );
  must("accept offer", await api(requester, "POST", `offers/${offer.id}/accept`));
  const order = await waitOrder(requester, request.id);
  for (let i = 0; i < 20; i++) {
    if ((await api(requester, "POST", `payments/orders/${order.id}/checkout`)).ok) break;
    await sleep(700);
  }
  must("fake-confirm", await api(requester, "POST", `payments/orders/${order.id}/fake-confirm`));
  await waitStatus(requester, order.id, "Funded");
  must(
    "purchased",
    await api(traveler, "POST", `orders/${order.id}/purchased`, {
      receiptFileId: await upload(traveler, "dispute-evidence"),
      note: "Bought from the store, packing now.",
    }),
  );
  await waitStatus(requester, order.id, "ItemPurchased");
  must("in-transit", await api(traveler, "POST", `orders/${order.id}/in-transit`, { note: "On the way." }));
  await waitStatus(requester, order.id, "InTransit");
  const code = must("handover code", await api(requester, "GET", `orders/${order.id}/handover-code`));
  must("verify handover", await api(traveler, "POST", `orders/${order.id}/verify-handover`, { code: code.code ?? code }));
  let done = await waitStatus(requester, order.id, "Completed", ["Delivered"]);
  if (done !== "Completed") {
    must("confirm receipt", await api(requester, "POST", `orders/${order.id}/confirm`));
    done = await waitStatus(requester, order.id, "Completed");
  }
  for (let i = 0; i < 15 && done !== "Completed"; i++) {
    await sleep(800);
    done = (await api(requester, "GET", `orders/${order.id}`)).data?.order?.status;
  }
  if (done !== "Completed") fail(`order ${order.id} not completed before review (${done})`);
  must("review traveler", await api(requester, "POST", "reviews", { orderId: order.id, rating: reviews.forTraveler.rating, comment: reviews.forTraveler.comment }));
  must("review requester", await api(traveler, "POST", "reviews", { orderId: order.id, rating: reviews.forRequester.rating, comment: reviews.forRequester.comment }));
}

// --------------------------------------------------------------------------- data
const PEOPLE = [
  {
    slug: "sara-hassan",
    fullName: "Sara Hassan",
    country: "GB",
    city: "London",
    languages: ["en", "ar"],
    phone: "+447700900121",
    bio: "Cairo-born, London-based. I fly home every few months and usually have 8–12 kg spare in the hold. Reliable handovers in Nasr City or New Cairo.",
  },
  {
    slug: "omar-farid",
    fullName: "Omar Farid",
    country: "EG",
    city: "Cairo",
    languages: ["ar", "en"],
    phone: "+201001112233",
    bio: "Product designer in Maadi. I regularly need UK/EU skincare and gadgets that take forever to ship. Prefer travelers who message clearly before flying.",
  },
  {
    slug: "layla-mansour",
    fullName: "Layla Mansour",
    country: "AE",
    city: "Dubai",
    languages: ["ar", "en"],
    phone: "+971501234567",
    bio: "Based in Dubai Marina. Monthly trips to Cairo — can pick up from Dubai Mall / City Walk. Soft packaging only, no liquids over 100 ml in cabin.",
  },
  {
    slug: "james-whitfield",
    fullName: "James Whitfield",
    country: "GB",
    city: "Manchester",
    languages: ["en"],
    phone: "+447911123456",
    bio: "Software engineer commuting Manchester ↔ Cairo for family. Happy to carry sealed retail items. Meet at Terminal 3 arrivals or Heliopolis.",
  },
  {
    slug: "nour-eldeen",
    fullName: "Nour Eldeen",
    country: "DE",
    city: "Berlin",
    languages: ["de", "ar", "en"],
    phone: "+491701234567",
    bio: "Medical resident in Berlin. Fly to Alexandria twice a year. Careful with fragile items — bubble wrap and original boxes preferred.",
  },
  {
    slug: "maya-ibrahim",
    fullName: "Maya Ibrahim",
    country: "US",
    city: "New York",
    languages: ["en", "ar"],
    phone: "+12125550198",
    bio: "Brooklyn → Cairo corridor. I shop US brands that are overpriced or unavailable in Egypt. Can buy from Sephora, Best Buy, or Target before departure.",
  },
  {
    slug: "youssef-kamal",
    fullName: "Youssef Kamal",
    country: "SA",
    city: "Riyadh",
    languages: ["ar", "en"],
    phone: "+966501112233",
    bio: "Riyadh consultant with weekly Cairo flights some seasons. Good for Gulf-stocked electronics and cosmetics. Meet near City Stars or Mall of Arabia.",
  },
  {
    slug: "hannah-berger",
    fullName: "Hannah Berger",
    country: "DE",
    city: "Munich",
    languages: ["de", "en"],
    phone: "+4915112345678",
    bio: "Munich → Cairo via EgyptAir. I pack light for work trips and often have 5–10 kg free. Receipts and original packaging on request.",
  },
  {
    slug: "karim-said",
    fullName: "Karim Said",
    country: "EG",
    city: "Giza",
    languages: ["ar", "en"],
    phone: "+201223334455",
    bio: "Looking for specific supplements and baby gear from Europe. Flexible on reward if the traveler can meet in Giza or Dokki evenings.",
  },
  {
    slug: "amina-rashid",
    fullName: "Amina Rashid",
    country: "AE",
    city: "Abu Dhabi",
    languages: ["ar", "en"],
    phone: "+971521112233",
    bio: "Abu Dhabi ↔ Cairo for family. Comfortable carrying sealed cosmetics and clothing. Prefer weekend handovers.",
  },
  {
    slug: "daniel-cohen",
    fullName: "Daniel Cohen",
    country: "FR",
    city: "Paris",
    languages: ["fr", "en"],
    phone: "+33612345678",
    bio: "Paris-based photographer visiting Cairo for shoots. Spare luggage space on return legs. Can pick up from Sephora / Fnac before CDG.",
  },
  {
    slug: "farah-nabil",
    fullName: "Farah Nabil",
    country: "EG",
    city: "Alexandria",
    languages: ["ar", "en"],
    phone: "+201005556677",
    bio: "Alexandria requester — often need UK school supplies and sports kit for my kids. Happy to collect from Cairo airport if needed.",
  },
  {
    slug: "tom-reynolds",
    fullName: "Tom Reynolds",
    country: "CA",
    city: "Toronto",
    languages: ["en"],
    phone: "+14165550123",
    bio: "Toronto → Cairo twice a year. Can source Canadian / US pharmacy brands. Soft bags only under the seat limit.",
  },
  {
    slug: "rania-fouad",
    fullName: "Rania Fouad",
    country: "TR",
    city: "Istanbul",
    languages: ["tr", "ar", "en"],
    phone: "+905321112233",
    bio: "Istanbul → Cairo regularly. Great for Turkish cosmetics, textiles, and light electronics. Meet in Zamalek or Nasr City.",
  },
];

const TRIPS = [
  { traveler: "sara-hassan", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", days: 8, hours: 5.5, capacityKg: 12, pricePerKg: 9, currency: "USD", notes: "EgyptAir evening flight. Soft bags preferred. Can meet Nasr City or New Cairo the morning after landing." },
  { traveler: "sara-hassan", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", days: 22, hours: 5.5, capacityKg: 8, pricePerKg: 8, currency: "USD", notes: "Second trip this month — lighter bag this time. Ideal for cosmetics or a small gadget." },
  { traveler: "layla-mansour", originCountry: "AE", originCity: "Dubai", destinationCountry: "EG", destinationCity: "Cairo", days: 5, hours: 4, capacityKg: 15, pricePerKg: 7, currency: "USD", notes: "Flydubai morning departure. Can buy from Dubai Mall the day before. No aerosols." },
  { traveler: "layla-mansour", originCountry: "AE", originCity: "Dubai", destinationCountry: "EG", destinationCity: "Alexandria", days: 18, hours: 4.5, capacityKg: 10, pricePerKg: 8, currency: "USD", notes: "Landing Borg El Arab — convenient if you're in Alexandria or the north coast." },
  { traveler: "james-whitfield", originCountry: "GB", originCity: "Manchester", destinationCountry: "EG", destinationCity: "Cairo", days: 11, hours: 6, capacityKg: 14, pricePerKg: 8.5, currency: "GBP", notes: "Direct MAN–CAI. Happy to stop at Boots / Selfridges before the airport. Receipts kept." },
  { traveler: "nour-eldeen", originCountry: "DE", originCity: "Berlin", destinationCountry: "EG", destinationCity: "Alexandria", days: 14, hours: 4.5, capacityKg: 9, pricePerKg: 10, currency: "EUR", notes: "Fragile-friendly. I double-box and label. Handover in Alexandria or Borg El Arab." },
  { traveler: "maya-ibrahim", originCountry: "US", originCity: "New York", destinationCountry: "EG", destinationCity: "Cairo", days: 16, hours: 11, capacityKg: 11, pricePerKg: 12, currency: "USD", notes: "JFK → CAI. Can shop Best Buy / Sephora / Target in NYC. Weight and dimensions confirmed before checkout." },
  { traveler: "youssef-kamal", originCountry: "SA", originCity: "Riyadh", destinationCountry: "EG", destinationCity: "Cairo", days: 6, hours: 3, capacityKg: 18, pricePerKg: 6, currency: "USD", notes: "Short hop — good for sealed electronics and gift boxes. Meet City Stars evening of arrival." },
  { traveler: "hannah-berger", originCountry: "DE", originCity: "Munich", destinationCountry: "EG", destinationCity: "Cairo", days: 12, hours: 4, capacityKg: 7, pricePerKg: 11, currency: "EUR", notes: "Work trip with spare hold space. Prefer items under 3 kg each. Receipts available." },
  { traveler: "amina-rashid", originCountry: "AE", originCity: "Abu Dhabi", destinationCountry: "EG", destinationCity: "Cairo", days: 9, hours: 4, capacityKg: 13, pricePerKg: 7.5, currency: "USD", notes: "Weekend flight. Cosmetics and clothing welcome. Soft packaging only." },
  { traveler: "daniel-cohen", originCountry: "FR", originCity: "Paris", destinationCountry: "EG", destinationCity: "Cairo", days: 19, hours: 4.5, capacityKg: 6, pricePerKg: 12, currency: "EUR", notes: "Light bag — skincare, books, small electronics. Can collect from Sephora Opéra." },
  { traveler: "tom-reynolds", originCountry: "CA", originCity: "Toronto", destinationCountry: "EG", destinationCity: "Cairo", days: 25, hours: 12, capacityKg: 10, pricePerKg: 11, currency: "USD", notes: "Long haul. Best for items hard to find in Egypt (pharmacy brands, specialty gear)." },
  { traveler: "rania-fouad", originCountry: "TR", originCity: "Istanbul", destinationCountry: "EG", destinationCity: "Cairo", days: 7, hours: 2.5, capacityKg: 16, pricePerKg: 6.5, currency: "USD", notes: "IST–CAI. Turkish cosmetics, textiles, light gifts. Meet Zamalek or Nasr City." },
];

const REQUESTS = [
  { requester: "omar-farid", title: "CeraVe PM Facial Moisturizing Lotion 89 ml", description: "Please buy the blue CeraVe PM lotion (not the AM one). Sealed, unopened. Happy with Boots or Superdrug packaging.", category: "cosmetics", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", itemUrl: "https://www.cerave.com/", itemPrice: 18, weightKg: 0.25, offeredReward: 15, currency: "USD", neededInDays: 20 },
  { requester: "omar-farid", title: "Sony WH-1000XM5 noise-cancelling headphones (black)", description: "UK stock preferred. Keep original box and warranty card. Can meet in Maadi any evening after you land.", category: "electronics", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", itemUrl: null, itemPrice: 280, weightKg: 0.9, offeredReward: 45, currency: "USD", neededInDays: 25 },
  { requester: "karim-said", title: "Optimum Nutrition Gold Standard Whey — Double Chocolate 2.27 kg", description: "Authentic tub only (hologram sticker). Check the expiry is at least 12 months out.", category: "sports", originCountry: "GB", originCity: "Manchester", destinationCountry: "EG", destinationCity: "Cairo", itemUrl: null, itemPrice: 55, weightKg: 2.5, offeredReward: 25, currency: "GBP", neededInDays: 18 },
  { requester: "farah-nabil", title: "Nike Dunk Low Retro — Men's size EU 43, white/black", description: "Panda colourway. UK 8.5 / EU 43. New with box. Flexible on exact store if stock is limited.", category: "clothing", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Alexandria", itemUrl: null, itemPrice: 110, weightKg: 1.4, offeredReward: 35, currency: "GBP", neededInDays: 30 },
  { requester: "farah-nabil", title: "LEGO Technic Ferrari 488 GTE (42125) — sealed", description: "For my son's birthday. Must be factory sealed. Can collect from Cairo if that's easier for the traveler.", category: "toys", originCountry: "DE", originCity: "Berlin", destinationCountry: "EG", destinationCity: "Alexandria", itemUrl: null, itemPrice: 160, weightKg: 2.2, offeredReward: 40, currency: "EUR", neededInDays: 28 },
  { requester: "omar-farid", title: "Apple MagSafe Charger + USB-C cable (2 m)", description: "Official Apple accessories. White MagSafe puck and a long USB-C cable. Receipt appreciated.", category: "electronics", originCountry: "AE", originCity: "Dubai", destinationCountry: "EG", destinationCity: "Cairo", itemUrl: null, itemPrice: 65, weightKg: 0.35, offeredReward: 18, currency: "USD", neededInDays: 14 },
  { requester: "karim-said", title: "La Roche-Posay Anthelios UVMune 400 Invisible Fluid 50 ml ×2", description: "Two bottles of the invisible fluid SPF50+. EU batch preferred. Keep cool — no checked-bag heat if possible.", category: "cosmetics", originCountry: "FR", originCity: "Paris", destinationCountry: "EG", destinationCity: "Cairo", itemUrl: null, itemPrice: 42, weightKg: 0.2, offeredReward: 20, currency: "EUR", neededInDays: 22 },
  { requester: "farah-nabil", title: "Dyson Airwrap Complete Long — nickel/copper", description: "Full set with all attachments and case. New sealed. Happy to discuss reward if weight is an issue.", category: "electronics", originCountry: "AE", originCity: "Dubai", destinationCountry: "EG", destinationCity: "Alexandria", itemUrl: null, itemPrice: 480, weightKg: 2.8, offeredReward: 70, currency: "USD", neededInDays: 35 },
  { requester: "omar-farid", title: "Kindle Paperwhite (16 GB, signature light) — black", description: "Latest Paperwhite with USB-C. Include the sleeve if it's on offer. Amazon UK or US fine.", category: "electronics", originCountry: "US", originCity: "New York", destinationCountry: "EG", destinationCity: "Cairo", itemUrl: null, itemPrice: 160, weightKg: 0.5, offeredReward: 30, currency: "USD", neededInDays: 24 },
  { requester: "karim-said", title: "Aptamil Profutura Stage 2 formula — 800 g ×3", description: "Three sealed tins. Check batch dates. Soft bag packing so they don't dent.", category: "baby", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", itemUrl: null, itemPrice: 75, weightKg: 2.7, offeredReward: 30, currency: "GBP", neededInDays: 16 },
  { requester: "farah-nabil", title: "The Ordinary Niacinamide 10% + Zinc 1% (60 ml) ×3", description: "Three bottles. Check they are not near expiry. Boots / Deciem UK stock preferred.", category: "cosmetics", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Alexandria", itemUrl: null, itemPrice: 24, weightKg: 0.3, offeredReward: 14, currency: "GBP", neededInDays: 19 },
  { requester: "omar-farid", title: "Patagonia Better Sweater fleece — Men's M, navy", description: "Genuine Patagonia. Soft-pack without a hanger. Tag attached is fine.", category: "clothing", originCountry: "US", originCity: "New York", destinationCountry: "EG", destinationCity: "Cairo", itemUrl: null, itemPrice: 139, weightKg: 0.7, offeredReward: 28, currency: "USD", neededInDays: 27 },
  { requester: "karim-said", title: "Atomic Habits + Deep Work (hardcover pair)", description: "Two hardcovers, English editions. Can be gently used if clean — new preferred.", category: "books", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", itemUrl: null, itemPrice: 40, weightKg: 1.1, offeredReward: 12, currency: "GBP", neededInDays: 21 },
  { requester: "farah-nabil", title: "Philips Avent Natural Response bottles starter set", description: "Newborn starter set with anti-colic valves. EU plug adapters not needed — bottles only.", category: "baby", originCountry: "DE", originCity: "Munich", destinationCountry: "EG", destinationCity: "Alexandria", itemUrl: null, itemPrice: 55, weightKg: 1.0, offeredReward: 22, currency: "EUR", neededInDays: 23 },
];

const OPEN_OFFERS = [
  { traveler: "sara-hassan", requestTitle: "CeraVe PM Facial Moisturizing Lotion 89 ml", reward: 18, message: "Landing next week — I can grab this from Boots Heathrow before the flight." },
  { traveler: "james-whitfield", requestTitle: "Optimum Nutrition Gold Standard Whey — Double Chocolate 2.27 kg", reward: 28, message: "Easy to pick up in Manchester. Soft bag, no problem with the weight." },
  { traveler: "layla-mansour", requestTitle: "Apple MagSafe Charger + USB-C cable (2 m)", reward: 20, message: "Dubai Mall Apple Store has stock. I can meet in Cairo the same evening." },
  { traveler: "daniel-cohen", requestTitle: "La Roche-Posay Anthelios UVMune 400 Invisible Fluid 50 ml ×2", reward: 22, message: "I'll get both bottles from Sephora before CDG. Cabin bag, kept upright." },
  { traveler: "maya-ibrahim", requestTitle: "Kindle Paperwhite (16 GB, signature light) — black", reward: 35, message: "Can order from Amazon US for pickup near JFK. Box stays sealed." },
];

const COMPLETED = [
  {
    traveler: "sara-hassan",
    requester: "omar-farid",
    trip: { originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", days: 4, hours: 5, capacityKg: 5, pricePerKg: 9, currency: "USD", notes: "Earlier London→Cairo flight — still open for light items if timing works." },
    request: { title: "iPad Magic Keyboard (11-inch, white)", description: "Delivered successfully.", category: "electronics", originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", itemPrice: 320, weightKg: 1.2, offeredReward: 50, currency: "USD" },
    reward: 50,
    reviews: {
      forTraveler: { rating: 5, comment: "Sara was clear on timing, packed carefully, and met exactly where we agreed in New Cairo. Would request with her again." },
      forRequester: { rating: 5, comment: "Omar replied quickly, paid on time, and the handover code worked first try. Smooth experience." },
    },
  },
  {
    traveler: "layla-mansour",
    requester: "karim-said",
    trip: { originCountry: "AE", originCity: "Dubai", destinationCountry: "EG", destinationCity: "Cairo", days: 3, hours: 4, capacityKg: 6, pricePerKg: 7, currency: "USD", notes: "Dubai→Cairo return with a little space left after a prior delivery." },
    request: { title: "Nespresso Vertuo pods variety pack (100 capsules)", description: "Delivered.", category: "home", originCountry: "AE", originCity: "Dubai", destinationCountry: "EG", destinationCity: "Cairo", itemPrice: 70, weightKg: 1.5, offeredReward: 22, currency: "USD" },
    reward: 22,
    reviews: {
      forTraveler: { rating: 5, comment: "Layla bought the exact variety pack I asked for and kept the receipt. Handover at City Stars was easy." },
      forRequester: { rating: 4, comment: "Karim was flexible on meeting time. Communication was good throughout." },
    },
  },
  {
    traveler: "maya-ibrahim",
    requester: "farah-nabil",
    trip: { originCountry: "US", originCity: "New York", destinationCountry: "EG", destinationCity: "Cairo", days: 5, hours: 11, capacityKg: 4, pricePerKg: 12, currency: "USD", notes: "JFK→CAI with leftover capacity after a completed US cosmetics run." },
    request: { title: "Ulta Beauty skincare haul (CeraVe + Neutrogena set)", description: "Delivered set of sealed skincare.", category: "cosmetics", originCountry: "US", originCity: "New York", destinationCountry: "EG", destinationCity: "Cairo", itemPrice: 95, weightKg: 1.0, offeredReward: 40, currency: "USD" },
    reward: 40,
    reviews: {
      forTraveler: { rating: 5, comment: "Maya sourced everything on my list and even photographed the receipts. Felt completely trustworthy." },
      forRequester: { rating: 5, comment: "Farah was organised with the handover and confirmed quickly. Highly recommend." },
    },
  },
];

// --------------------------------------------------------------------------- main
async function listMine(actor, path) {
  const r = await api(actor, "GET", path);
  return Array.isArray(r.data) ? r.data : r.data?.items ?? [];
}


async function main() {
  log(`Seeding marketplace via ${API}`);
  const adminLogin = await login(ADMIN.email, ADMIN.password);
  if (!adminLogin) fail(`admin login failed for ${ADMIN.email}`);
  const admin = adminLogin;
  log(`Admin OK (${admin.email})`);

  const bySlug = {};
  for (const person of PEOPLE) {
    log(`· member ${person.fullName}`);
    const actor = await ensureMember(person);
    await ensureKyc(actor, admin, person.country);
    await waitTripReady(actor);
    bySlug[person.slug] = actor;
    await sleep(600);
  }
  log(`Members ready: ${Object.keys(bySlug).length}`);

  const createdTrips = [];
  const travelerSlugs = [...new Set(TRIPS.map((t) => t.traveler))];
  for (const slug of travelerSlugs) {
    const actor = bySlug[slug];
    const existing = await listMine(actor, "trips/mine");
    for (const trip of TRIPS.filter((x) => x.traveler === slug)) {
      const already = existing.find(
        (t) =>
          t.status !== "Cancelled" &&
          t.originCity === trip.originCity &&
          t.destinationCity === trip.destinationCity &&
          Number(t.totalCapacityKg) === trip.capacityKg &&
          (t.notes ?? "").startsWith(trip.notes.slice(0, 48)),
      );
      if (already) {
        createdTrips.push(already);
        continue;
      }
      const created = must(
        `trip ${slug} ${trip.originCity}→${trip.destinationCity}`,
        await api(actor, "POST", "trips", {
          originCountry: trip.originCountry,
          originCity: trip.originCity,
          destinationCountry: trip.destinationCountry,
          destinationCity: trip.destinationCity,
          departureAt: when(trip.days, trip.hours),
          arrivalAt: when(trip.days, trip.hours + 1),
          capacityKg: trip.capacityKg,
          pricePerKg: trip.pricePerKg,
          currency: trip.currency,
          notes: trip.notes,
          acknowledgeProhibitedItems: true,
        }),
      );
      createdTrips.push(created);
      log(`  trip ${created.originCity} → ${created.destinationCity} (${slug})`);
    }
  }

  const createdRequests = [];
  const requesterSlugs = [...new Set(REQUESTS.map((r) => r.requester))];
  for (const slug of requesterSlugs) {
    const actor = bySlug[slug];
    const existing = await listMine(actor, "requests/mine");
    for (const r of REQUESTS.filter((x) => x.requester === slug)) {
      const already = existing.find((x) => x.title === r.title && x.status !== "Cancelled");
      if (already) {
        createdRequests.push(already);
        continue;
      }
      const created = must(
        `request ${r.title.slice(0, 40)}`,
        await api(actor, "POST", "requests", {
          title: r.title,
          description: r.description,
          category: r.category,
          originCountry: r.originCountry,
          originCity: r.originCity,
          destinationCountry: r.destinationCountry,
          destinationCity: r.destinationCity,
          itemUrl: r.itemUrl,
          itemPrice: r.itemPrice,
          weightKg: r.weightKg,
          offeredReward: r.offeredReward,
          currency: r.currency,
          neededBy: when(r.neededInDays),
          imageFileIds: [],
        }),
      );
      createdRequests.push(created);
      log(`  request "${created.title}" (${slug})`);
    }
  }

  // Open offers (only when request still Open and traveler has a matching-ish trip)
  for (const o of OPEN_OFFERS) {
    const traveler = bySlug[o.traveler];
    const request = createdRequests.find((r) => r.title === o.requestTitle && (r.status === "Open" || !r.status));
    if (!request) {
      log(`  skip offer (request missing/closed): ${o.requestTitle}`);
      continue;
    }
    const trip = createdTrips.find(
      (t) =>
        t.traveler?.userId === traveler.id &&
        t.originCountry === request.originCountry &&
        t.destinationCountry === request.destinationCountry &&
        (t.status === "Active" || t.status === "Full" || !t.status),
    ) ?? createdTrips.find((t) => t.traveler?.userId === traveler.id && (t.status === "Active" || !t.status));
    if (!trip) {
      log(`  skip offer (no trip for ${o.traveler})`);
      continue;
    }
    const existing = await api(traveler, "GET", "offers/mine");
    const offers = existing.data?.items ?? existing.data ?? [];
    if (offers.some((x) => x.requestId === request.id || x.request?.id === request.id)) {
      log(`  offer already exists for “${o.requestTitle}”`);
      continue;
    }
    const r = await retry404(() =>
      api(traveler, "POST", "offers", { tripId: trip.id, requestId: request.id, reward: o.reward, message: o.message }),
    );
    if (r.ok) log(`  offer on “${o.requestTitle}” from ${o.traveler}`);
    else log(`  offer skipped (${r.status}): ${JSON.stringify(r.data).slice(0, 160)}`);
  }

  // Completed orders + reviews (only if requester has no completed orders yet)
  for (const c of COMPLETED) {
    const traveler = bySlug[c.traveler];
    const requester = bySlug[c.requester];
    const orders = await api(requester, "GET", "orders/mine");
    const items = orders.data?.items ?? orders.data ?? [];
    if (items.some((o) => o.status === "Completed")) {
      log(`  skip completed flow for ${c.requester} (already has completed orders)`);
      continue;
    }
    log(`· completing order: ${c.request.title}`);
    const trip = must(
      "completed trip",
      await api(traveler, "POST", "trips", {
        ...c.trip,
        departureAt: when(c.trip.days, c.trip.hours),
        arrivalAt: when(c.trip.days, c.trip.hours + 1),
        acknowledgeProhibitedItems: true,
      }),
    );
    const request = must(
      "completed request",
      await api(requester, "POST", "requests", {
        ...c.request,
        itemUrl: null,
        neededBy: when(c.trip.days + 10),
        imageFileIds: [],
      }),
    );
    await completeOrder({ traveler, requester, trip, request, reward: c.reward, reviews: c.reviews });
    log(`  completed + reviewed: ${c.request.title}`);
  }

  const publicTrips = await api(null, "GET", "trips?pageSize=1");
  const publicRequests = await api(null, "GET", "requests?pageSize=1");
  log("\nDone.");
  log(`  Browse trips:    http://localhost:3000/trips  (about ${publicTrips.data?.total ?? "?"} listed)`);
  log(`  Browse requests: http://localhost:3000/requests (about ${publicRequests.data?.total ?? "?"} listed)`);
  log(`  Seed password:   ${PASSWORD}`);
  log(`  Example login:   sara-hassan@${DOMAIN}`);
  log(`  Example login:   omar-farid@${DOMAIN}`);
}

main().catch((e) => {
  console.error(e);
  process.exit(1);
});
