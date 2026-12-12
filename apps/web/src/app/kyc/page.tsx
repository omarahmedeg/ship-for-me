import type { Metadata } from "next";
import { BadgeCheck, Clock, ShieldAlert } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Alert, Card, CardBody, PageHeader } from "@shipforme/ui";
import type { KycSubmission, MyProfile } from "@shipforme/api-client";
import { KycForm } from "@/components/kyc-form";
import { formatDate } from "@/lib/format";
import { sGet, sGetOrNull } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("kyc"))("title"), robots: { index: false } };
}

export default async function KycPage() {
  const [me, submission, t, locale] = await Promise.all([sGet<MyProfile>("profiles/me"), sGetOrNull<KycSubmission>("kyc/me"), getTranslations("kyc"), getLocale()]);
  const status = me.profile.kycStatus;

  return (
    <div className="container-page max-w-3xl py-8">
      <PageHeader title={t("title")} description={t("subtitle")} />

      {status === "Approved" ? (
        <Card><CardBody className="flex items-start gap-4 p-6">
          <BadgeCheck className="size-8 shrink-0 text-success-600" aria-hidden />
          <div><h2 className="font-semibold">{t("approvedTitle")}</h2><p className="mt-1 text-sm text-muted">{t("approvedBody")}</p></div>
        </CardBody></Card>
      ) : status === "Pending" ? (
        <Card><CardBody className="flex items-start gap-4 p-6">
          <Clock className="size-8 shrink-0 text-brand-600" aria-hidden />
          <div>
            <h2 className="font-semibold">{t("pendingTitle")}</h2>
            <p className="mt-1 text-sm text-muted">{t("pendingBody")}</p>
            {submission && <p className="mt-2 text-xs text-muted">{t("submittedOn", { date: formatDate(submission.submittedAt, locale) })}</p>}
          </div>
        </CardBody></Card>
      ) : (
        <div className="space-y-6">
          {status === "Rejected" && (
            <Alert tone="danger" title={t("rejectedTitle")}>
              {submission?.rejectionReason ?? t("rejectedBody")}
            </Alert>
          )}
          {status === "Required" && <Alert tone="warning" title={t("requiredTitle")}>{t("requiredBody")}</Alert>}
          <Card><CardBody className="p-6">
            <div className="mb-5 flex items-start gap-3"><ShieldAlert className="mt-0.5 size-5 shrink-0 text-brand-600" aria-hidden /><p className="text-sm text-ink-soft">{t("why")}</p></div>
            <KycForm />
          </CardBody></Card>
        </div>
      )}
    </div>
  );
}
