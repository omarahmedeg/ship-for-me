import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@shipforme/ui";
import { OpenDisputeForm } from "@/components/dispute-forms";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("disputes"))("openDispute"), robots: { index: false } };
}

export default async function NewDisputePage({ searchParams }: { searchParams: Promise<{ orderId?: string }> }) {
  const { orderId } = await searchParams;
  if (!orderId || !/^[0-9a-f-]{36}$/i.test(orderId)) notFound();
  const t = await getTranslations("disputes");
  return (
    <div className="container-page max-w-2xl py-8">
      <PageHeader title={t("openDispute")} description={t("openSubtitle")} />
      <OpenDisputeForm orderId={orderId} />
    </div>
  );
}
