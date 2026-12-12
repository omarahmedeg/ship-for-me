import type { Metadata } from "next";
import Link from "next/link";
import { getLocale, getTranslations } from "next-intl/server";
import { Alert, Badge, Card, CardBody, CardHeader, CardTitle } from "@shipforme/ui";
import type { DisputeDetail } from "@shipforme/api-client";
import { DisputeReply } from "@/components/dispute-forms";
import { SecureFile } from "@/components/secure-image";
import { StatusBadge } from "@/components/status-badge";
import { formatDateTime, formatMoney } from "@/lib/format";
import { sGet } from "@/lib/server-api";
import { getCurrentUser } from "@/lib/session-server";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("disputes"))("detailTitle"), robots: { index: false } };
}

export default async function DisputePage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const [detail, user, t, locale] = await Promise.all([sGet<DisputeDetail>(`disputes/${id}`), getCurrentUser(), getTranslations("disputes"), getLocale()]);
  const { dispute: d, messages } = detail;
  const resolved = d.status === "Resolved";

  return (
    <div className="container-page max-w-3xl py-8">
      <div className="mb-6 flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="text-2xl font-bold">{t.has(`reasons.${d.reason}`) ? t(`reasons.${d.reason}`) : d.reason}</h1>
          <p className="mt-1 text-sm text-muted">
            <Link href={`/orders/${d.orderId}`} className="text-brand-600 hover:underline">{t("viewOrder")}</Link> · {t("openedOn", { date: formatDateTime(d.createdAt, locale) })}
          </p>
        </div>
        <StatusBadge status={d.status} />
      </div>

      {resolved ? (
        <Alert tone="success" title={t("resolvedTitle")} className="mb-6">
          <p>{d.resolution && t.has(`resolutions.${d.resolution}`) ? t(`resolutions.${d.resolution}`) : d.resolution}{d.resolution === "Split" && d.refundAmount ? ` (${t("refundOf", { amount: formatMoney(d.refundAmount, d.currency, locale) })})` : ""}</p>
          {d.resolutionNote && <p className="mt-2 whitespace-pre-line">{d.resolutionNote}</p>}
        </Alert>
      ) : (
        <Alert tone="info" className="mb-6">{t("inReview", { date: formatDateTime(d.responseDueAt, locale) })}</Alert>
      )}

      <Card className="mb-6">
        <CardHeader><CardTitle>{t("conversation")}</CardTitle></CardHeader>
        <CardBody className="space-y-4">
          {messages.map((m) => {
            const mine = m.authorId === user?.id;
            return (
              <div key={m.id} className={`flex ${mine ? "justify-end" : "justify-start"}`}>
                <div className={`max-w-[85%] rounded-2xl px-4 py-3 text-sm ${m.isStaff ? "border border-brand-200 bg-brand-50" : mine ? "bg-brand-600 text-white" : "bg-canvas"}`}>
                  <p className={`mb-1 text-xs font-semibold ${mine && !m.isStaff ? "text-white/80" : "text-muted"}`}>{m.isStaff ? <Badge tone="brand">{t("supportTeam")}</Badge> : mine ? t("you") : t("otherParty")}</p>
                  <p className="whitespace-pre-line">{m.body}</p>
                  {m.fileIds.length > 0 && <div className="mt-2 flex flex-wrap gap-2">{m.fileIds.map((f) => <SecureFile key={f} fileId={f} alt={t("evidenceFile")} className="size-20" />)}</div>}
                  <p className={`mt-1 text-[11px] ${mine && !m.isStaff ? "text-white/70" : "text-muted"}`}>{formatDateTime(m.createdAt, locale)}</p>
                </div>
              </div>
            );
          })}
        </CardBody>
      </Card>

      {!resolved && <Card><CardBody><DisputeReply disputeId={d.id} /></CardBody></Card>}
    </div>
  );
}
