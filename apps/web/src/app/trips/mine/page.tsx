import type { Metadata } from "next";
import Link from "next/link";
import { Plane } from "lucide-react";
import { getTranslations } from "next-intl/server";
import { EmptyState, PageHeader, buttonClass } from "@shipforme/ui";
import type { Trip } from "@shipforme/api-client";
import { TripCard } from "@/components/marketplace";
import { StatusBadge } from "@/components/status-badge";
import { sGet } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("trips"))("myTrips") };
}

export default async function MyTripsPage() {
  const [trips, t] = await Promise.all([sGet<Trip[]>("trips/mine"), getTranslations("trips")]);
  return (
    <div className="container-page py-8">
      <PageHeader title={t("myTrips")} actions={<Link href="/trips/new" className={buttonClass({ variant: "accent" })}>{t("postTrip")}</Link>} />
      {trips.length === 0 ? (
        <EmptyState icon={<Plane className="size-6" />} title={t("noTripsYet")} description={t("noTripsYetHint")} action={<Link href="/trips/new" className={buttonClass()}>{t("postTrip")}</Link>} />
      ) : (
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          {trips.map((trip) => (
            <div key={trip.id} className="relative">
              <StatusBadge status={trip.status} className="absolute end-3 top-3 z-10" />
              <TripCard trip={trip} />
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
