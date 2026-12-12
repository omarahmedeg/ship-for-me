// Lists the HTTP endpoints of the generated OpenAPI documents. Usage: node scripts/print-paths.mjs identity orders [--admin]
import { readFileSync } from "node:fs";

const args = process.argv.slice(2);
const includeAdmin = args.includes("--admin");
for (const svc of args.filter((a) => !a.startsWith("--"))) {
  const spec = JSON.parse(readFileSync(`packages/api-client/openapi/${svc}.json`, "utf8"));
  console.log(`## ${svc}`);
  for (const [path, ops] of Object.entries(spec.paths)) {
    if (path.includes("/admin") !== includeAdmin) continue;
    for (const [method, op] of Object.entries(ops)) {
      if (!["get", "post", "put", "patch", "delete"].includes(method)) continue;
      const body = op.requestBody?.content?.["application/json"]?.schema?.$ref?.split("/").pop();
      console.log(`${method.toUpperCase()} ${path}${body ? ` <${body}>` : ""}`);
    }
  }
}
