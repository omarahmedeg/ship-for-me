import type { Metadata } from "next";
import Link from "next/link";
import { Package } from "lucide-react";
import { getTranslations } from "next-intl/server";
import { EmptyState, PageHeader, buttonClass } from "@shipforme/ui";
import type { DeliveryRequest } from "@shipforme/api-client";
import { RequestCard } from "@/components/marketplace";
import { StatusBadge } from "@/components/status-badge";
import { sGet } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("requests"))("myRequests") };
}

export default async function MyRequestsPage() {
  const [requests, t] = await Promise.all([sGet<DeliveryRequest[]>("requests/mine"), getTranslations("requests")]);
  return (
    <div className="container-page py-8">
      <PageHeader title={t("myRequests")} actions={<Link href="/requests/new" className={buttonClass({ variant: "accent" })}>{t("postRequest")}</Link>} />
      {requests.length === 0 ? (
        <EmptyState icon={<Package className="size-6" />} title={t("noRequestsYet")} description={t("noRequestsYetHint")} action={<Link href="/requests/new" className={buttonClass()}>{t("postRequest")}</Link>} />
      ) : (
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          {requests.map((r) => (
            <div key={r.id} className="relative">
              <StatusBadge status={r.status} className="absolute end-3 top-3 z-10" />
              <RequestCard request={r} />
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
