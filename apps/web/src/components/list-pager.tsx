import Link from "next/link";
import { useTranslations } from "next-intl";
import { buttonClass } from "@shipforme/ui";

type Params = Record<string, string | string[] | undefined>;

/** Builds a URL that keeps the current filters and changes only the page. */
export function pageHref(basePath: string, params: Params, page: number) {
  const qs = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (k === "page" || v === undefined || v === "") continue;
    for (const item of Array.isArray(v) ? v : [v]) qs.append(k, item);
  }
  if (page > 1) qs.set("page", String(page));
  const s = qs.toString();
  return s ? `${basePath}?${s}` : basePath;
}

export function ListPager({ basePath, params, page, totalPages }: { basePath: string; params: Params; page: number; totalPages: number }) {
  const t = useTranslations("common");
  if (totalPages <= 1) return null;
  return (
    <nav className="mt-8 flex items-center justify-between gap-3" aria-label="Pagination">
      {page > 1 ? (
        <Link href={pageHref(basePath, params, page - 1)} className={buttonClass({ variant: "secondary", size: "sm" })} rel="prev">{t("previous")}</Link>
      ) : <span />}
      <span className="tabular text-sm text-muted">{t("pageOf", { page, pages: totalPages })}</span>
      {page < totalPages ? (
        <Link href={pageHref(basePath, params, page + 1)} className={buttonClass({ variant: "secondary", size: "sm" })} rel="next">{t("next")}</Link>
      ) : <span />}
    </nav>
  );
}

export function first(v: string | string[] | undefined): string | undefined {
  return Array.isArray(v) ? v[0] : v;
}

export function pageOf(v: string | string[] | undefined): number {
  const n = Number(first(v));
  return Number.isInteger(n) && n > 0 ? Math.min(n, 1000) : 1;
}
