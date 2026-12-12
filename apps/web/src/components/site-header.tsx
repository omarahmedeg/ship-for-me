"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useTranslations } from "next-intl";
import { buttonClass, cn } from "@shipforme/ui";
import { Logo } from "./logo";
import { useUser } from "./providers";
import { LocaleSwitcher } from "./locale-switcher";
import { NotificationBell } from "./notification-bell";
import { UserMenu } from "./user-menu";

export function SiteHeader() {
  const t = useTranslations("nav");
  const user = useUser();
  const pathname = usePathname();

  const links = [
    { href: "/trips", label: t("findTrips") },
    { href: "/requests", label: t("browseRequests") },
    ...(user ? [{ href: "/orders", label: t("orders") }, { href: "/messages", label: t("messages") }] : [{ href: "/#how-it-works", label: t("howItWorks") }]),
  ];

  return (
    <header className="sticky top-0 z-40 border-b border-line bg-surface/90 backdrop-blur">
      <div className="container-page flex h-16 items-center justify-between gap-4">
        <div className="flex items-center gap-8">
          <Logo />
          <nav className="hidden items-center gap-1 md:flex" aria-label={t("primary")}>
            {links.map((l) => (
              <Link
                key={l.href}
                href={l.href}
                aria-current={pathname === l.href || (l.href.length > 1 && pathname.startsWith(l.href)) ? "page" : undefined}
                className={cn("rounded-lg px-3 py-2 text-sm font-medium text-ink-soft hover:bg-brand-50 hover:text-ink", pathname.startsWith(l.href) && l.href.length > 1 && "bg-brand-50 text-ink")}
              >
                {l.label}
              </Link>
            ))}
          </nav>
        </div>

        <div className="flex items-center gap-1.5">
          <LocaleSwitcher />
          {user ? (
            <>
              <NotificationBell />
              <UserMenu />
            </>
          ) : (
            <>
              <Link href="/login" className={buttonClass({ variant: "ghost", size: "sm" })}>{t("login")}</Link>
              <Link href="/register" className={buttonClass({ size: "sm" })}>{t("register")}</Link>
            </>
          )}
        </div>
      </div>
    </header>
  );
}
