import type { Metadata } from "next";
import Link from "next/link";
import { ArrowRight, Handshake } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Badge, Card, EmptyState, PageHeader, cn } from "@shipforme/ui";
import type { Offer, Paged } from "@shipforme/api-client";
import { ListPager, first, pageHref, pageOf } from "@/components/list-pager";
import { StatusBadge, StatusLabel } from "@/components/status-badge";
import { formatDate, formatMoney } from "@/lib/format";
import { sGet } from "@/lib/server-api";
import { getCurrentUser } from "@/lib/session-server";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("offers"))("title") };
}

const ROLES = ["", "traveler", "requester"] as const;
const STATUSES = ["", "Pending", "Accepted", "Rejected", "Withdrawn", "Expired"] as const;

export default async function OffersPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const role = ROLES.find((r) => r === first(sp.role)) ?? "";
  const status = STATUSES.find((s) => s === first(sp.status)) ?? "";
  const [t, locale, user] = await Promise.all([getTranslations("offers"), getLocale(), getCurrentUser()]);
  const data = await sGet<Paged<Offer>>("offers/mine", { role: role || undefined, status: status || undefined, page: pageOf(sp.page), pageSize: 12 });

  const chip = (active: boolean) => cn("rounded-full border px-3.5 py-1.5 text-sm font-medium", active ? "border-brand-600 bg-brand-600 text-white" : "border-line bg-surface text-ink-soft hover:bg-brand-50");

  return (
    <div className="container-page py-8">
      <PageHeader title={t("title")} description={t("subtitle")} />

      <div className="mb-3 flex flex-wrap gap-2" role="group" aria-label={t("filterRole")}>
        {ROLES.map((r) => (
          <Link key={r} href={pageHref("/offers", { role: r, status }, 1)} className={chip(role === r)}>{r === "" ? t("allRoles") : r === "traveler" ? t("asTraveler") : t("asRequester")}</Link>
        ))}
      </div>
      <div className="mb-6 flex flex-wrap gap-2" role="group" aria-label={t("filterStatus")}>
        {STATUSES.map((s) => (
          <Link key={s} href={pageHref("/offers", { role, status: s }, 1)} className={chip(status === s)}>{s === "" ? t("allStatuses") : <StatusLabel status={s} />}</Link>
        ))}
      </div>

      {data.items.length === 0 ? (
        <EmptyState icon={<Handshake className="size-6" />} title={t("empty")} description={t("emptyHint")} />
      ) : (
        <ul className="space-y-3">
          {data.items.map((o) => (
            <li key={o.id}>
              <Link href={`/offers/${o.id}`} className="block rounded-card focus-visible:outline-offset-4">
                <Card className="p-5 transition hover:border-brand-200">
                  <div className="flex flex-wrap items-start justify-between gap-3">
                    <div className="min-w-0">
                      <p className="truncate font-semibold">{o.request?.title ?? "—"}</p>
                      {o.trip && (
                        <p className="mt-1 flex items-center gap-1.5 text-sm text-muted">
                          {o.trip.originCity}<ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden />{o.trip.destinationCity}
                          <span aria-hidden>·</span>{formatDate(o.trip.departureAt, locale)}
                        </p>
                      )}
                    </div>
                    <div className="flex flex-col items-end gap-1.5">
                      <p className="tabular font-bold">{formatMoney(o.reward, o.currency, locale)}</p>
                      <div className="flex gap-1.5">
                        {o.status === "Pending" && o.yourTurn && <Badge tone="accent">{t("yourTurn")}</Badge>}
                        <StatusBadge status={o.status} />
                      </div>
                    </div>
                  </div>
                  <p className="mt-3 text-xs text-muted">{o.travelerId === user?.id ? t("youAreTraveler") : t("youAreRequester")}</p>
                </Card>
              </Link>
            </li>
          ))}
        </ul>
      )}
      <ListPager basePath="/offers" params={{ role, status }} page={data.page} totalPages={data.totalPages ?? Math.ceil(data.total / data.pageSize)} />
    </div>
  );
}
