#!/usr/bin/env node
/**
 * i18n guard for apps/web:
 *  1. every locale has the same files and the same keys as `en`
 *  2. every static key used in code (`t("a.b")`) exists in `en`
 *  3. ICU placeholders match between locales
 * Dynamic keys (template literals) are checked by prefix only. Exits 1 on any problem so CI fails.
 */
import { readFileSync, readdirSync, statSync, existsSync } from "node:fs";
import { join, relative } from "node:path";

const root = join(import.meta.dirname, "..", "apps", "web");
const msgDir = join(root, "messages");
const LOCALES = readdirSync(msgDir).filter((d) => statSync(join(msgDir, d)).isDirectory());
const problems = [];

const flatten = (o, p = "", out = {}) => {
  for (const [k, v] of Object.entries(o)) {
    const key = p ? `${p}.${k}` : k;
    if (v && typeof v === "object" && !Array.isArray(v)) flatten(v, key, out);
    else out[key] = v;
  }
  return out;
};
const load = (l, f) => JSON.parse(readFileSync(join(msgDir, l, f), "utf8").replace(/^\uFEFF/, ""));
const placeholders = (s) => (typeof s === "string" ? [...new Set([...s.matchAll(/\{(\w+)[,}]/g)].map((m) => m[1]))].sort().join(",") : "");

// ---- 1 + 3: parity
const base = readdirSync(join(msgDir, "en")).filter((f) => f.endsWith(".json"));
const en = {};
for (const f of base) en[f.replace(".json", "")] = flatten(load("en", f));
for (const l of LOCALES.filter((x) => x !== "en")) {
  const files = readdirSync(join(msgDir, l)).filter((f) => f.endsWith(".json"));
  for (const f of base) if (!files.includes(f)) problems.push(`[${l}] missing file ${f}`);
  for (const f of files) {
    if (!base.includes(f)) { problems.push(`[${l}] extra file ${f}`); continue; }
    const a = en[f.replace(".json", "")];
    const b = flatten(load(l, f));
    for (const k of Object.keys(a)) {
      if (!(k in b)) problems.push(`[${l}] ${f}: missing key "${k}"`);
      else if (typeof a[k] === "string" && placeholders(a[k]) !== placeholders(b[k])) problems.push(`[${l}] ${f}: placeholder mismatch in "${k}" (en: ${placeholders(a[k])} / ${l}: ${placeholders(b[k])})`);
    }
    for (const k of Object.keys(b)) if (!(k in a)) problems.push(`[${l}] ${f}: extra key "${k}"`);
  }
}

// ---- 2: usage
const files = [];
const walk = (d) => {
  for (const e of readdirSync(d)) {
    const p = join(d, e);
    if (statSync(p).isDirectory()) { if (e !== "node_modules" && e !== ".next") walk(p); }
    else if (/\.(tsx?|mts)$/.test(e)) files.push(p);
  }
};
walk(join(root, "src"));

const splitTop = (s) => {
  const out = []; let depth = 0, cur = "", q = null;
  for (const ch of s) {
    if (q) { cur += ch; if (ch === q) q = null; continue; }
    if (ch === '"' || ch === "'" || ch === "`") { q = ch; cur += ch; continue; }
    if ("([{".includes(ch)) depth++;
    if (")]}".includes(ch)) depth--;
    if (ch === "," && depth === 0) { out.push(cur); cur = ""; } else cur += ch;
  }
  if (cur.trim()) out.push(cur);
  return out;
};

const NS = new Set(Object.keys(en));
const has = (ns, key) => key in en[ns] || Object.keys(en[ns]).some((k) => k.startsWith(`${key}.`));

for (const file of files) {
  const src = readFileSync(file, "utf8");
  const map = new Map(); // variable -> namespace
  for (const m of src.matchAll(/(?:const|let)\s+(\w+)\s*=\s*(?:await\s+)?(?:useTranslations|getTranslations)\(\s*"(\w+)"\s*\)/g)) map.set(m[1], m[2]);
  for (const m of src.matchAll(/(?:const|let)\s+\[([^\]]+)\]\s*=\s*await\s+Promise\.all\(\s*\[/g)) {
    const names = m[1].split(",").map((s) => s.trim());
    let i = m.index + m[0].length, depth = 1, body = "";
    for (; i < src.length && depth > 0; i++) { const ch = src[i]; if (ch === "[") depth++; if (ch === "]") depth--; if (depth > 0) body += ch; }
    splitTop(body).forEach((item, idx) => {
      const g = item.match(/getTranslations\(\s*"(\w+)"\s*\)/);
      if (g && names[idx]) map.set(names[idx], g[1]);
    });
  }
  // props like `te: ReturnType<...>` and other aliases aren't tracked; only direct variables are verified.
  for (const [v, ns] of map) {
    if (!NS.has(ns)) { problems.push(`${relative(root, file)}: unknown namespace "${ns}"`); continue; }
    const re = new RegExp(`(?<![\\w.])${v}(?:\\.(?:has|rich|raw))?\\(\\s*(?:"([^"]+)"|\`([^\`]+)\`)`, "g");
    for (const m of src.matchAll(re)) {
      const lit = m[1];
      const tpl = m[2];
      if (lit !== undefined) { if (!has(ns, lit)) problems.push(`${relative(root, file)}: ${ns}.${lit} not in en`); }
      else if (tpl && tpl.includes("${")) {
        const prefix = tpl.slice(0, tpl.indexOf("${"));
        if (prefix && !Object.keys(en[ns]).some((k) => k.startsWith(prefix))) problems.push(`${relative(root, file)}: dynamic prefix ${ns}.${prefix}.* not in en`);
      }
    }
  }
}

if (problems.length) {
  console.error(`i18n check failed (${problems.length}):\n` + problems.map((p) => ` - ${p}`).join("\n"));
  process.exit(1);
}
console.log(`i18n OK: ${base.length} namespaces x ${LOCALES.length} locales, ${files.length} source files scanned`);
