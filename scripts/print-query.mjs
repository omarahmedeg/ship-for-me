// Lists GET endpoints with their query parameters. Usage: node scripts/print-query.mjs [--admin] svc1 svc2 ...
import { readFileSync } from "node:fs";
const args = process.argv.slice(2);
const admin = args.includes("--admin");
for (const s of args.filter((a) => !a.startsWith("--"))) {
  const spec = JSON.parse(readFileSync(`packages/api-client/openapi/${s}.json`, "utf8"));
  for (const [p, ops] of Object.entries(spec.paths)) {
    if (p.includes("/admin") !== admin || !ops.get) continue;
    console.log(`${s} GET ${p} ? ${(ops.get.parameters ?? []).filter((x) => x.in === "query").map((x) => x.name).join(",")}`);
  }
}
