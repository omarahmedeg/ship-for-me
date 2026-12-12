// Regenerates TypeScript types from each service's OpenAPI document.
// Requires the local stack (deploy/docker-compose) to be running. Usage: pnpm gen:api
import { execFileSync } from "node:child_process";
import { mkdirSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const out = join(root, "packages/api-client");
const project = process.env.COMPOSE_PROJECT ?? "shipforme";

const services = [
  "identity", "profiles", "trips", "requests", "matching", "orders", "payments",
  "notifications", "media", "reviews", "disputes", "chat", "fraud", "adminbff",
];

mkdirSync(join(out, "openapi"), { recursive: true });
mkdirSync(join(out, "src/generated"), { recursive: true });

for (const name of services) {
  const json = execFileSync("docker", ["exec", `${project}-${name}-1`, "curl", "-fsS", "http://localhost:8080/openapi/v1.json"], {
    encoding: "utf8",
    maxBuffer: 64 * 1024 * 1024,
  });
  const spec = JSON.parse(json);
  writeFileSync(join(out, "openapi", `${name}.json`), JSON.stringify(spec, null, 2));
  console.log(`${name}: ${Object.keys(spec.paths ?? {}).length} paths, ${Object.keys(spec.components?.schemas ?? {}).length} schemas`);
}

for (const name of services) {
  execFileSync("pnpm", ["exec", "openapi-typescript", join(out, "openapi", `${name}.json`), "-o", join(out, "src/generated", `${name}.ts`)], {
    cwd: out,
    stdio: "inherit",
    shell: true,
  });
}

