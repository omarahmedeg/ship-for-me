// Prints compact DTO shapes from the generated OpenAPI documents. Usage: node scripts/print-schemas.mjs orders:OrderDto,OrderDetailDto matching:OfferDto
import { readFileSync } from "node:fs";

const ref = (p) => p.$ref?.split("/").pop();
function t(p) {
  if (p.$ref) return ref(p);
  if (p.type === "array") return `${t(p.items)}[]`;
  if (p.enum) return `enum(${p.enum.join("|")})`;
  if (p.oneOf) return p.oneOf.map(t).filter((x) => x !== "null").join("|");
  let ty = Array.isArray(p.type) ? `${p.type.filter((x) => x !== "null").join("|")}?` : p.type;
  if (p.additionalProperties) ty = `map<${t(p.additionalProperties)}>`;
  return ty + (p.format ? `:${p.format}` : "");
}

for (const arg of process.argv.slice(2)) {
  const [svc, list] = arg.split(":");
  const spec = JSON.parse(readFileSync(`packages/api-client/openapi/${svc}.json`, "utf8"));
  for (const name of list.split(",")) {
    const schema = spec.components.schemas[name];
    if (!schema) { console.log(`${name}: NOT FOUND`); continue; }
    const props = Object.entries(schema.properties ?? {}).map(([k, v]) => `${k}${schema.required?.includes(k) ? "" : "?"}:${t(v)}`);
    console.log(`${name} { ${props.join(", ")} }`);
  }
}
