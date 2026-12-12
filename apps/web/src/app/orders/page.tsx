import type { Metadata } from "next";
import Link from "next/link";
import { Package } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Card, EmptyState, PageHeader, cn } from "@shipforme/ui";
import type { DeliveryRequest, Order, Paged } from "@shipforme/api-client";
import { ListPager, first, pageHref, pageOf } from "@/components/list-pager";
import { StatusBadge, StatusLabel } from "@/components/status-badge";
import { formatDate, formatMoney, toNumber } from "@/lib/format";
import { publicGet, sGet } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("orders"))("title") };
}

const ROLES = ["", "traveler", "requester"] as const;
const FILTERS = ["", "active", "Completed", "Cancelled"] as const;
const ACTIVE = new Set(["AwaitingPayment", "Funded", "ItemPurchased", "InTransit", "Delivered", "Disputed", "OnHold"]);

export default async function OrdersPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const role = ROLES.find((r) => r === first(sp.role)) ?? "";
  const filter = FILTERS.find((s) => s === first(sp.status)) ?? "";
  const [t, locale] = await Promise.all([getTranslations("orders"), getLocale()]);
  const data = await sGet<Paged<Order>>("orders/mine", { role: role || undefined, status: filter && filter !== "active" ? filter : undefined, page: pageOf(sp.page), pageSize: 12 });
  const items = filter === "active" ? data.items.filter((o) => ACTIVE.has(o.status)) : data.items;
  const requests = new Map((await Promise.all([...new Set(items.map((o) => o.requestId))].map(async (id) => [id, await publicGet<DeliveryRequest>(`requests/${id}`)] as const))));

  const chip = (active: boolean) => cn("rounded-full border px-3.5 py-1.5 text-sm font-medium", active ? "border-brand-600 bg-brand-600 text-white" : "border-line bg-surface text-ink-soft hover:bg-brand-50");

  return (
    <div className="container-page py-8">
      <PageHeader title={t("title")} description={t("subtitle")} />
      <div className="mb-3 flex flex-wrap gap-2">
        {ROLES.map((r) => <Link key={r} href={pageHref("/orders", { role: r, status: filter }, 1)} className={chip(role === r)}>{r === "" ? t("allRoles") : r === "traveler" ? t("asTraveler") : t("asRequester")}</Link>)}
      </div>
      <div className="mb-6 flex flex-wrap gap-2">
        {FILTERS.map((s) => <Link key={s} href={pageHref("/orders", { role, status: s }, 1)} className={chip(filter === s)}>{s === "" ? t("allStatuses") : s === "active" ? t("inProgress") : <StatusLabel status={s} />}</Link>)}
      </div>

      {items.length === 0 ? (
        <EmptyState icon={<Package className="size-6" />} title={t("empty")} description={t("emptyHint")} />
      ) : (
        <ul className="space-y-3">
          {items.map((o) => (
            <li key={o.id}>
              <Link href={`/orders/${o.id}`} className="block rounded-card focus-visible:outline-offset-4">
                <Card className="p-5 transition hover:border-brand-200">
                  <div className="flex flex-wrap items-start justify-between gap-3">
                    <div className="min-w-0">
                      <p className="truncate font-semibold">{requests.get(o.requestId)?.title ?? t("order")}</p>
                      <p className="mt-1 text-sm text-muted">{o.yourRole === "traveler" ? t("youAreTraveler") : t("youAreRequester")} · {formatDate(o.createdAt, locale)}</p>
                    </div>
                    <div className="flex flex-col items-end gap-1.5">
                      <p className="tabular font-bold">{formatMoney(toNumber(o.reward) + toNumber(o.itemPrice), o.currency, locale)}</p>
                      <StatusBadge status={o.status} />
                    </div>
                  </div>
                </Card>
              </Link>
            </li>
          ))}
        </ul>
      )}
      <ListPager basePath="/orders" params={{ role, status: filter }} page={data.page} totalPages={data.totalPages ?? Math.ceil(data.total / data.pageSize)} />
    </div>
  );
}