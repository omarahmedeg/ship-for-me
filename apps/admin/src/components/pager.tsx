import Link from "next/link";
import { buttonClass, cn } from "@shipforme/ui";

type Params = Record<string, string | string[] | undefined>;

export function hrefWith(basePath: string, params: Params, patch: Record<string, string | number | undefined>) {
  const qs = new URLSearchParams();
  for (const [k, v] of Object.entries({ ...params, ...patch })) {
    if (v === undefined || v === "" || (k === "page" && Number(v) <= 1)) continue;
    for (const item of Array.isArray(v) ? v : [String(v)]) qs.append(k, item);
  }
  const s = qs.toString();
  return s ? `${basePath}?${s}` : basePath;
}

export function Pager({ basePath, params, page, pageSize, total }: { basePath: string; params: Params; page: number; pageSize: number; total: number }) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  return (
    <nav className="mt-4 flex items-center justify-between gap-3" aria-label="Pagination">
      <span className="tabular text-sm text-muted">{total.toLocaleString("en-GB")} {total === 1 ? "result" : "results"}</span>
      {pages > 1 && (
        <div className="flex items-center gap-3">
          {page > 1 ? <Link href={hrefWith(basePath, params, { page: page - 1 })} className={buttonClass({ variant: "secondary", size: "sm" })}>Previous</Link> : null}
          <span className="tabular text-sm text-muted">Page {page} of {pages}</span>
          {page < pages ? <Link href={hrefWith(basePath, params, { page: page + 1 })} className={buttonClass({ variant: "secondary", size: "sm" })}>Next</Link> : null}
        </div>
      )}
    </nav>
  );
}

/** A row of links acting as a filter; keeps other query params, resets the page. */
export function FilterChips({ basePath, params, name, options }: { basePath: string; params: Params; name: string; options: { value: string; label: string }[] }) {
  const current = (Array.isArray(params[name]) ? params[name]![0] : params[name]) ?? "";
  return (
    <div className="flex flex-wrap gap-2" role="group" aria-label={name}>
      {options.map((o) => (
        <Link
          key={o.value}
          href={hrefWith(basePath, params, { [name]: o.value || undefined, page: 1 })}
          aria-current={current === o.value ? "true" : undefined}
          className={cn("rounded-full border px-3 py-1 text-sm font-medium", current === o.value ? "border-brand-600 bg-brand-600 text-white" : "border-line bg-surface text-ink-soft hover:bg-brand-50")}
        >
          {o.label}
        </Link>
      ))}
    </div>
  );
}
