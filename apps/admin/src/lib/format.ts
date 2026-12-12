const LOCALE = "en-GB";

export const toNumber = (v: string | number | null | undefined) => (v === null || v === undefined || v === "" ? 0 : typeof v === "number" ? v : Number(v));

export function formatMoney(value: string | number | null | undefined, currency: string) {
  try {
    return new Intl.NumberFormat(LOCALE, { style: "currency", currency }).format(toNumber(value));
  } catch {
    return `${toNumber(value).toFixed(2)} ${currency}`;
  }
}

export const formatDateTime = (iso: string | null | undefined) =>
  iso ? new Intl.DateTimeFormat(LOCALE, { dateStyle: "medium", timeStyle: "short", timeZone: "UTC" }).format(new Date(iso)) + " UTC" : "—";

export const formatDate = (iso: string | null | undefined) =>
  iso ? new Intl.DateTimeFormat(LOCALE, { dateStyle: "medium", timeZone: "UTC" }).format(new Date(iso)) : "—";

export function relative(iso: string | null | undefined) {
  if (!iso) return "—";
  const diff = (new Date(iso).getTime() - Date.now()) / 1000;
  const rtf = new Intl.RelativeTimeFormat(LOCALE, { numeric: "auto" });
  const abs = Math.abs(diff);
  if (abs < 3600) return rtf.format(Math.round(diff / 60), "minute");
  if (abs < 86400) return rtf.format(Math.round(diff / 3600), "hour");
  return rtf.format(Math.round(diff / 86400), "day");
}

export const shortId = (id: string | null | undefined) => (id ? id.slice(0, 8) : "—");

export const first = (v: string | string[] | undefined) => (Array.isArray(v) ? v[0] : v);
export const pageOf = (v: string | string[] | undefined) => Math.max(1, Number.parseInt(first(v) ?? "1", 10) || 1);
