"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useTranslations } from "next-intl";
import { LayoutDashboard, MessageSquare, Package, Plane, Wallet } from "lucide-react";
import { cn } from "@shipforme/ui";
import { useUser } from "./providers";

/** Thumb-reach navigation for signed-in users on phones. */
export function MobileNav() {
  const t = useTranslations("nav");
  const user = useUser();
  const pathname = usePathname();
  if (!user) return null;

  const items = [
    { href: "/dashboard", icon: LayoutDashboard, label: t("dashboard") },
    { href: "/trips", icon: Plane, label: t("findTrips") },
    { href: "/orders", icon: Package, label: t("orders") },
    { href: "/messages", icon: MessageSquare, label: t("messages") },
    { href: "/wallet", icon: Wallet, label: t("wallet") },
  ];

  return (
    <nav className="fixed inset-x-0 bottom-0 z-40 border-t border-line bg-surface/95 pb-[env(safe-area-inset-bottom)] backdrop-blur md:hidden" aria-label={t("primary")}>
      <ul className="grid grid-cols-5">
        {items.map(({ href, icon: Icon, label }) => {
          const active = pathname === href || pathname.startsWith(`${href}/`);
          return (
            <li key={href}>
              <Link href={href} aria-current={active ? "page" : undefined} className={cn("flex flex-col items-center gap-0.5 py-2 text-[11px] font-medium", active ? "text-brand-600" : "text-muted")}>
                <Icon className="size-5" aria-hidden />
                {label}
              </Link>
            </li>
          );
        })}
      </ul>
    </nav>
  );
}
