// k6: sign-in + write path (create trip) for users prepared by scripts/e2e-flow.mjs style fixtures.
// Creates N verified, KYC-approved users first (see tests/load/README.md), then:
//   k6 run -e API=http://localhost:5100/api/v1 -e USERS=users.json tests/load/auth-and-write.js
import http from "k6/http";
import { check, sleep } from "k6";
import { SharedArray } from "k6/data";

const API = __ENV.API || "http://localhost:5100/api/v1";
const users = new SharedArray("users", () => JSON.parse(open(__ENV.USERS || "./users.json")));

export const options = {
  scenarios: { write: { executor: "constant-arrival-rate", rate: 20, timeUnit: "1s", duration: "3m", preAllocatedVUs: 50, maxVUs: 150 } },
  thresholds: {
    http_req_failed: ["rate<0.02"],
    "http_req_duration{kind:login}": ["p(95)<800"],
    "http_req_duration{kind:write}": ["p(95)<600"],
  },
};

export default function () {
  const u = users[Math.floor(Math.random() * users.length)];
  const login = http.post(`${API}/auth/login`, JSON.stringify({ email: u.email, password: u.password }), {
    headers: { "content-type": "application/json" },
    tags: { kind: "login" },
  });
  // 429 is expected once a single account trips the login rate limiter; that is the limiter working.
  if (!check(login, { "login ok or limited": (r) => r.status === 200 || r.status === 429 }) || login.status !== 200) return;

  const dep = new Date(Date.now() + 14 * 86400e3).toISOString();
  const res = http.post(
    `${API}/trips`,
    JSON.stringify({ originCountry: "GB", originCity: "London", destinationCountry: "EG", destinationCity: "Cairo", departureAt: dep, capacityKg: 10, pricePerKg: 8, currency: "USD", acknowledgeProhibitedItems: true }),
    { headers: { "content-type": "application/json", authorization: `Bearer ${login.json("accessToken")}`, "idempotency-key": `${__VU}-${__ITER}-${Date.now()}` }, tags: { kind: "write" } },
  );
  check(res, { "trip created or rate limited": (r) => r.status === 201 || r.status === 429 });
  sleep(0.5);
}
