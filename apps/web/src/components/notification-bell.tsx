"use client";

import Link from "next/link";
import { useEffect } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Bell } from "lucide-react";
import { useTranslations } from "next-intl";
import { apiGet, createHubConnection } from "@shipforme/api-client";

const GATEWAY = process.env.NEXT_PUBLIC_GATEWAY_URL || "http://localhost:5100";

/** Unread count badge. Updated live over SignalR, with a slow poll as the safety net if the socket is blocked. */
export function NotificationBell() {
  const t = useTranslations("nav");
  const qc = useQueryClient();
  const { data } = useQuery({
    queryKey: ["notifications", "unread"],
    queryFn: () => apiGet<{ count: number }>("notifications/unread-count"),
    refetchInterval: 60_000,
  });

  useEffect(() => {
    const hub = createHubConnection("notifications", GATEWAY);
    hub.on("notification", () => {
      qc.invalidateQueries({ queryKey: ["notifications"] });
    });
    hub.start().catch(() => undefined);
    return () => {
      hub.stop().catch(() => undefined);
    };
  }, [qc]);

  const count = data?.count ?? 0;
  return (
    <Link href="/notifications" className="relative rounded-xl p-2 text-ink-soft hover:bg-brand-50" aria-label={count ? t("notificationsUnread", { count }) : t("notifications")}>
      <Bell className="size-5" aria-hidden />
      {count > 0 && (
        <span className="absolute -end-0.5 -top-0.5 flex min-w-4 items-center justify-center rounded-full bg-accent-500 px-1 text-[10px] font-bold leading-4 text-white">
          {count > 99 ? "99+" : count}
        </span>
      )}
    </Link>
  );
}
