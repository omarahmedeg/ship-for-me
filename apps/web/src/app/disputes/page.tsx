import type { Metadata } from "next";
import Link from "next/link";
import { ShieldAlert } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Badge, Card, EmptyState, PageHeader } from "@shipforme/ui";
import type { Dispute, Paged } from "@shipforme/api-client";
import { ListPager, pageOf } from "@/components/list-pager";
import { StatusBadge } from "@/components/status-badge";
import { formatDate } from "@/lib/format";
import { sGet } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("disputes"))("title"), robots: { index: false } };
}

export default async function DisputesPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const [data, t, locale] = await Promise.all([sGet<Paged<Dispute>>("disputes/mine", { page: pageOf(sp.page), pageSize: 12 }), getTranslations("disputes"), getLocale()]);
  return (
    <div className="container-page py-8">
      <PageHeader title={t("title")} description={t("subtitle")} />
      {data.items.length === 0 ? (
        <EmptyState icon={<ShieldAlert className="size-6" />} title={t("empty")} description={t("emptyHint")} />
      ) : (
        <ul className="space-y-3">
          {data.items.map((d) => (
            <li key={d.id}>
              <Link href={`/disputes/${d.id}`} className="block rounded-card focus-visible:outline-offset-4">
                <Card className="flex flex-wrap items-center justify-between gap-3 p-5 transition hover:border-brand-200">
                  <div>
                    <p className="font-semibold">{t.has(`reasons.${d.reason}`) ? t(`reasons.${d.reason}`) : d.reason}</p>
                    <p className="mt-1 text-sm text-muted">{t("openedOn", { date: formatDate(d.createdAt, locale) })}</p>
                  </div>
                  <div className="flex items-center gap-2">
                    {d.overdue && <Badge tone="danger">{t("overdue")}</Badge>}
                    <StatusBadge status={d.status} />
                  </div>
                </Card>
              </Link>
            </li>
          ))}
        </ul>
      )}
      <ListPager basePath="/disputes" params={sp} page={data.page} totalPages={data.totalPages ?? Math.ceil(data.total / data.pageSize)} />
    </div>
  );
}
