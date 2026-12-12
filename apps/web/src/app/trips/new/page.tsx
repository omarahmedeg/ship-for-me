import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@shipforme/ui";
import { TripForm } from "@/components/trip-form";
import { KycNudge } from "@/components/kyc-nudge";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("trips"))("postTrip") };
}

export default async function NewTripPage() {
  const t = await getTranslations("trips");
  return (
    <div className="container-page max-w-3xl py-8">
      <PageHeader title={t("postTrip")} description={t("postTripSubtitle")} />
      <KycNudge />
      <TripForm />
    </div>
  );
}
