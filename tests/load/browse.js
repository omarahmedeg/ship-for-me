// k6 load test for the public read path (what most traffic is): listing and detail views through the gateway.
//   k6 run -e API=http://localhost:5100/api/v1 tests/load/browse.js
// Thresholds are the SLOs in docs/runbooks/slo.md; the run fails (exit 99) if they are missed.
import http from "k6/http";
import { check, sleep } from "k6";

const API = __ENV.API || "http://localhost:5100/api/v1";

export const options = {
  scenarios: {
    browse: {
      executor: "ramping-vus",
      stages: [
        { duration: "1m", target: 50 },
        { duration: "3m", target: 200 },
        { duration: "1m", target: 0 },
      ],
      gracefulRampDown: "30s",
    },
  },
  thresholds: {
    http_req_failed: ["rate<0.01"],
    "http_req_duration{kind:list}": ["p(95)<400"],
    "http_req_duration{kind:detail}": ["p(95)<300"],
  },
};

export default function () {
  const trips = http.get(`${API}/trips?page=1&pageSize=20`, { tags: { kind: "list" } });
  check(trips, { "trips 200": (r) => r.status === 200 });
  const requests = http.get(`${API}/requests?page=1&pageSize=20`, { tags: { kind: "list" } });
  check(requests, { "requests 200": (r) => r.status === 200 });

  const items = (trips.json("items") || []);
  if (items.length) {
    const t = items[Math.floor(Math.random() * items.length)];
    const detail = http.get(`${API}/trips/${t.id}`, { tags: { kind: "detail" } });
    check(detail, { "trip detail 200": (r) => r.status === 200 });
  }
  sleep(1 + Math.random() * 2);
}
