import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@shipforme/ui";
import type { Trip } from "@shipforme/api-client";
import { TripForm } from "@/components/trip-form";
import { publicGet } from "@/lib/server-api";
import { getCurrentUser } from "@/lib/session-server";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("trips"))("editTrip"), robots: { index: false } };
}

export default async function EditTripPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const [user, t] = await Promise.all([getCurrentUser(), getTranslations("trips")]);
  const trip = /^[0-9a-f-]{36}$/i.test(id) ? await publicGet<Trip>(`trips/${id}`) : null;
  if (!trip || trip.traveler.userId !== user?.id) notFound();
  return (
    <div className="container-page max-w-3xl py-8">
      <PageHeader title={t("editTrip")} />
      <TripForm trip={trip} />
    </div>
  );
}
