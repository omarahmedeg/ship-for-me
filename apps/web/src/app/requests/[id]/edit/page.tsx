import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@shipforme/ui";
import type { DeliveryRequest } from "@shipforme/api-client";
import { RequestForm } from "@/components/request-form";
import { publicGet } from "@/lib/server-api";
import { getCurrentUser } from "@/lib/session-server";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("requests"))("editRequest"), robots: { index: false } };
}

export default async function EditRequestPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const [user, t] = await Promise.all([getCurrentUser(), getTranslations("requests")]);
  const request = /^[0-9a-f-]{36}$/i.test(id) ? await publicGet<DeliveryRequest>(`requests/${id}`) : null;
  if (!request || request.requester.userId !== user?.id) notFound();
  return (
    <div className="container-page max-w-3xl py-8">
      <PageHeader title={t("editRequest")} />
      <RequestForm request={request} />
    </div>
  );
}
