import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@shipforme/ui";
import { RequestForm } from "@/components/request-form";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("requests"))("postRequest") };
}

export default async function NewRequestPage() {
  const t = await getTranslations("requests");
  return (
    <div className="container-page max-w-3xl py-8">
      <PageHeader title={t("postRequest")} description={t("postRequestSubtitle")} />
      <RequestForm />
    </div>
  );
}
