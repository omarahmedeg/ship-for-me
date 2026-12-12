"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useQueryClient } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { LayoutDashboard, LogOut, MessageSquare, Package, Settings, ShieldCheck, Wallet } from "lucide-react";
import { Avatar, Menu, MenuContent, MenuItem, MenuLabel, MenuSeparator, MenuTrigger } from "@shipforme/ui";
import { useUser } from "./providers";

export function UserMenu() {
  const t = useTranslations("nav");
  const user = useUser();
  const router = useRouter();
  const qc = useQueryClient();
  if (!user) return null;

  async function logout() {
    await fetch("/api/auth/logout", { method: "POST" });
    qc.clear();
    router.replace("/");
    router.refresh();
  }

  const items = [
    { href: "/dashboard", icon: LayoutDashboard, label: t("dashboard") },
    { href: "/orders", icon: Package, label: t("orders") },
    { href: "/messages", icon: MessageSquare, label: t("messages") },
    { href: "/wallet", icon: Wallet, label: t("wallet") },
    { href: "/kyc", icon: ShieldCheck, label: t("verification") },
    { href: "/settings", icon: Settings, label: t("settings") },
  ];

  return (
    <Menu>
      <MenuTrigger className="rounded-full ring-offset-2 hover:ring-2 hover:ring-brand-200" aria-label={t("account")}>
        <Avatar name={user.fullName} size={36} />
      </MenuTrigger>
      <MenuContent>
        <MenuLabel className="normal-case tracking-normal">
          <span className="block truncate text-sm font-semibold text-ink">{user.fullName}</span>
          <span className="block truncate text-xs font-normal text-muted">{user.email}</span>
        </MenuLabel>
        <MenuSeparator />
        {items.map(({ href, icon: Icon, label }) => (
          <MenuItem key={href} asChild>
            <Link href={href}>
              <Icon className="size-4 text-muted" aria-hidden />
              {label}
            </Link>
          </MenuItem>
        ))}
        <MenuSeparator />
        <MenuItem onSelect={logout}>
          <LogOut className="size-4 text-muted" aria-hidden />
          {t("logout")}
        </MenuItem>
      </MenuContent>
    </Menu>
  );
}
