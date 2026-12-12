import { getRequestConfig } from "next-intl/server";
import { cookies, headers } from "next/headers";

export const LOCALES = ["en", "ar"] as const;
export type Locale = (typeof LOCALES)[number];
export const LOCALE_COOKIE = "sfm_locale";
export const RTL: Locale[] = ["ar"];

export function isLocale(value: string | undefined): value is Locale {
  return !!value && (LOCALES as readonly string[]).includes(value);
}

export async function resolveLocale(): Promise<Locale> {
  const fromCookie = (await cookies()).get(LOCALE_COOKIE)?.value;
  if (isLocale(fromCookie)) return fromCookie;
  const accept = (await headers()).get("accept-language") ?? "";
  return accept.toLowerCase().startsWith("ar") ? "ar" : "en";
}

/** One JSON file per namespace under messages/<locale>/, so translators and reviewers work on small files. */
export const NAMESPACES = [
  "meta", "common", "nav", "footer", "auth", "home", "trips", "requests", "categories", "offers", "orders", "status",
  "checkout", "chat", "wallet", "notifications", "settings", "kyc", "disputes", "reviews", "dashboard", "errors", "legal", "profile",
] as const;

export default getRequestConfig(async () => {
  const locale = await resolveLocale();
  const entries = await Promise.all(
    NAMESPACES.map(async (ns) => [ns, (await import(`../../messages/${locale}/${ns}.json`)).default] as const),
  );
  return { locale, messages: Object.fromEntries(entries), timeZone: "UTC" };
});
