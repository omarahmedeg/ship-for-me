"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Bell, CheckCheck } from "lucide-react";
import { Button, EmptyState, Pagination, Skeleton, cn } from "@shipforme/ui";
import { apiGet, apiPost, type NotificationItem, type Paged } from "@shipforme/api-client";
import { formatRelative } from "@/lib/format";

/** Only same-site paths are followed from a notification, whatever the service put in `url`. */
const internal = (url?: string | null) => (url && url.startsWith("/") && !url.startsWith("//") ? url : null);

export function NotificationList() {
  const t = useTranslations("notifications");
  const locale = useLocale();
  const router = useRouter();
  const qc = useQueryClient();
  const [page, setPage] = useState(1);
  const [unreadOnly, setUnreadOnly] = useState(false);

  const { data, isLoading } = useQuery({
    queryKey: ["notifications", "list", page, unreadOnly],
    queryFn: () => apiGet<Paged<NotificationItem>>("notifications", { page, pageSize: 20, unreadOnly: unreadOnly || undefined }),
    placeholderData: (prev) => prev,
  });

  const markRead = useMutation({
    mutationFn: (id: string) => apiPost(`notifications/${id}/read`),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["notifications"] }),
  });
  const markAll = useMutation({
    mutationFn: () => apiPost("notifications/read-all"),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["notifications"] }),
  });

  function open(n: NotificationItem) {
    if (!n.read) markRead.mutate(n.id);
    const url = internal(n.url);
    if (url) router.push(url);
  }

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <div className="flex gap-2" role="group" aria-label={t("filter")}>
          {[false, true].map((u) => (
            <button
              key={String(u)}
              type="button"
              onClick={() => { setUnreadOnly(u); setPage(1); }}
              aria-pressed={unreadOnly === u}
              className={cn("rounded-full border px-3.5 py-1.5 text-sm font-medium", unreadOnly === u ? "border-brand-600 bg-brand-600 text-white" : "border-line bg-surface text-ink-soft hover:bg-brand-50")}
            >
              {u ? t("unread") : t("all")}
            </button>
          ))}
        </div>
        <Button variant="secondary" size="sm" loading={markAll.isPending} onClick={() => markAll.mutate()}><CheckCheck className="size-4" aria-hidden />{t("markAllRead")}</Button>
      </div>

      {isLoading ? (
        <div className="space-y-3">{[0, 1, 2, 3].map((i) => <Skeleton key={i} className="h-16 w-full" />)}</div>
      ) : !data?.items.length ? (
        <EmptyState icon={<Bell className="size-6" />} title={unreadOnly ? t("noUnread") : t("empty")} description={t("emptyHint")} />
      ) : (
        <ul className="divide-y divide-line overflow-hidden rounded-card border border-line bg-surface">
          {data.items.map((n) => (
            <li key={n.id}>
              <button type="button" onClick={() => open(n)} className={cn("flex w-full items-start gap-3 px-5 py-4 text-start hover:bg-canvas", !n.read && "bg-brand-50/60")}>
                <span className={cn("mt-1.5 size-2.5 shrink-0 rounded-full", n.read ? "bg-transparent" : "bg-accent-500")} aria-label={n.read ? undefined : t("unread")} />
                <span className="min-w-0 flex-1">
                  <span className="block text-sm font-semibold">{n.title}</span>
                  <span className="mt-0.5 block text-sm text-ink-soft">{n.body}</span>
                  <span className="mt-1 block text-xs text-muted">{formatRelative(n.createdAt, locale)}</span>
                </span>
              </button>
            </li>
          ))}
        </ul>
      )}
      {data && <Pagination page={data.page} pageSize={data.pageSize} total={data.total} onPage={setPage} labels={{ prev: t("previous"), next: t("next"), of: (p, n) => t("pageOf", { page: p, pages: n }) }} />}
    </div>
  );
}
