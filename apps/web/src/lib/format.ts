export function formatMoney(amount: number | null | undefined, currency: string, locale = "en"): string {
  if (amount === null || amount === undefined) return "-";
  try {
    return new Intl.NumberFormat(locale, { style: "currency", currency, maximumFractionDigits: 2 }).format(amount);
  } catch {
    return `${amount.toFixed(2)} ${currency}`;
  }
}

export function formatDate(value: string | Date | null | undefined, locale = "en", options: Intl.DateTimeFormatOptions = { dateStyle: "medium" }): string {
  if (!value) return "-";
  return new Intl.DateTimeFormat(locale, options).format(new Date(value));
}

export function formatDateTime(value: string | Date | null | undefined, locale = "en"): string {
  return formatDate(value, locale, { dateStyle: "medium", timeStyle: "short" });
}

export function formatRelative(value: string | Date, locale = "en", now = Date.now()): string {
  const diff = (new Date(value).getTime() - now) / 1000;
  const rtf = new Intl.RelativeTimeFormat(locale, { numeric: "auto" });
  const abs = Math.abs(diff);
  if (abs < 60) return rtf.format(Math.round(diff), "second");
  if (abs < 3600) return rtf.format(Math.round(diff / 60), "minute");
  if (abs < 86400) return rtf.format(Math.round(diff / 3600), "hour");
  if (abs < 86400 * 30) return rtf.format(Math.round(diff / 86400), "day");
  return rtf.format(Math.round(diff / (86400 * 30)), "month");
}

export function countryName(code: string, locale = "en"): string {
  try {
    return new Intl.DisplayNames([locale], { type: "region" }).of(code.toUpperCase()) ?? code;
  } catch {
    return code;
  }
}

/** Countries on the most common luggage corridors first, then the rest alphabetically by name. */
export const COUNTRY_CODES = [
  "EG", "US", "GB", "AE", "SA", "DE", "FR", "IT", "ES", "TR", "CA", "AU", "QA", "KW", "OM", "BH", "JO", "LB", "MA", "TN", "DZ", "SD", "IQ",
  "NL", "BE", "CH", "AT", "SE", "NO", "DK", "FI", "IE", "PT", "GR", "PL", "CZ", "RO", "RU", "UA", "IN", "PK", "BD", "CN", "JP", "KR", "SG",
  "MY", "TH", "ID", "PH", "VN", "BR", "MX", "AR", "ZA", "NG", "KE", "ET", "GH",
] as const;

/** Must match `Currencies.Supported` in ShipForMe.Contracts. */
export const CURRENCIES = ["USD", "EUR", "GBP", "EGP", "SAR", "AED"] as const;

export function toNumber(value: string | number | null | undefined): number {
  if (value === null || value === undefined || value === "") return 0;
  const n = typeof value === "number" ? value : Number(value);
  return Number.isFinite(n) ? n : 0;
}
