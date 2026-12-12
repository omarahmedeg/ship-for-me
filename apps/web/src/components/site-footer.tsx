import Link from "next/link";
import { getTranslations } from "next-intl/server";
import { Logo } from "./logo";

export async function SiteFooter() {
  const t = await getTranslations("footer");
  return (
    <footer className="border-t border-line bg-surface">
      <div className="container-page grid gap-8 py-10 md:grid-cols-[1.5fr_1fr_1fr]">
        <div>
          <Logo />
          <p className="mt-3 max-w-sm text-sm text-muted">{t("tagline")}</p>
        </div>
        <nav aria-label={t("product")}>
          <h2 className="text-sm font-semibold">{t("product")}</h2>
          <ul className="mt-3 space-y-2 text-sm text-muted">
            <li><Link href="/trips" className="hover:text-ink">{t("findTrips")}</Link></li>
            <li><Link href="/requests" className="hover:text-ink">{t("browseRequests")}</Link></li>
            <li><Link href="/safety" className="hover:text-ink">{t("safety")}</Link></li>
          </ul>
        </nav>
        <nav aria-label={t("legal")}>
          <h2 className="text-sm font-semibold">{t("legal")}</h2>
          <ul className="mt-3 space-y-2 text-sm text-muted">
            <li><Link href="/terms" className="hover:text-ink">{t("terms")}</Link></li>
            <li><Link href="/privacy" className="hover:text-ink">{t("privacy")}</Link></li>
            <li><Link href="/prohibited-items" className="hover:text-ink">{t("prohibited")}</Link></li>
          </ul>
        </nav>
      </div>
      <div className="border-t border-line py-4 text-center text-xs text-muted">© {new Date().getFullYear()} Ship For Me. {t("rights")}</div>
    </footer>
  );
}
