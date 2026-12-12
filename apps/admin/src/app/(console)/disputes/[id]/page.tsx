import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Alert, Badge, Card, CardBody, CardHeader, CardTitle, PageHeader } from "@shipforme/ui";
import type { DisputeDetail } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { ResolveDispute, StaffReply } from "@/components/dispute-staff";
import { SecureFile } from "@/components/secure-file";
import { StatusBadge } from "@/components/status-badge";
import { formatDateTime, formatMoney, relative, shortId, toNumber } from "@/lib/format";
import { sGetOrNull } from "@/lib/server-api";
import { getStaff } from "@/lib/session-server";

export const metadata: Metadata = { title: "Dispute" };

export default async function DisputePage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const [detail, me] = await Promise.all([sGetOrNull<DisputeDetail>(`disputes/${id}`), getStaff()]);
  if (!detail) notFound();
  const { dispute: d, messages } = detail;
  const resolved = d.status === "Resolved";
  const party = (uid: string) => (uid === d.travelerId ? "Traveler" : uid === d.requesterId ? "Requester" : "Staff");

  return (
    <>
      <PageHeader
        title={`Dispute ${shortId(d.id)}`}
        description={d.reason.replace(/_/g, " ")}
        actions={
          <>
            {!resolved && d.assignedTo !== me?.id && <ConfirmAction label={d.assignedTo ? "Take over" : "Assign to me"} variant="secondary" title="Assign this dispute to yourself?" path={`admin/disputes/${id}/assign`} successMessage="Assigned to you" />}
            {!resolved && <ResolveDispute disputeId={id} currency={d.currency} maxRefundable={toNumber(d.maxRefundable)} travelerId={d.travelerId} requesterId={d.requesterId} />}
          </>
        }
      />

      {resolved && (
        <Alert tone="success" className="mb-6" title={`Resolved ${formatDateTime(d.resolvedAt)}: ${d.resolution}${d.refundAmount ? ` (refund ${formatMoney(d.refundAmount, d.currency)})` : ""}`}>
          {d.resolutionNote}
        </Alert>
      )}
      {!resolved && d.overdue && <Alert tone="danger" className="mb-6" title="Overdue">The response deadline passed {relative(d.responseDueAt)}.</Alert>}

      <div className="grid gap-6 lg:grid-cols-[1fr_20rem]">
        <div className="space-y-6">
          <Card>
            <CardHeader><CardTitle>Conversation</CardTitle></CardHeader>
            <CardBody className="space-y-4">
              {messages.map((m) => (
                <div key={m.id} className={`rounded-xl border p-4 text-sm ${m.isInternal ? "border-amber-300 bg-amber-50" : m.isStaff ? "border-brand-200 bg-brand-50" : "border-line bg-surface"}`}>
                  <div className="mb-1 flex flex-wrap items-center gap-2 text-xs text-muted">
                    <strong className="text-ink">{party(m.authorId)}</strong>
                    {m.isInternal && <Badge tone="warning">Internal note</Badge>}
                    <span>{formatDateTime(m.createdAt)}</span>
                  </div>
                  <p className="whitespace-pre-line">{m.body}</p>
                  {m.fileIds.length > 0 && <div className="mt-3 grid grid-cols-2 gap-3 sm:grid-cols-3">{m.fileIds.map((f) => <SecureFile key={f} fileId={f} label="Evidence" className="h-36 w-full" />)}</div>}
                </div>
              ))}
            </CardBody>
          </Card>
          {!resolved && <Card><CardBody><StaffReply disputeId={id} /></CardBody></Card>}
        </div>

        <Card className="self-start">
          <CardHeader className="flex-row items-center justify-between"><CardTitle>Case</CardTitle><StatusBadge status={d.status} /></CardHeader>
          <CardBody>
            <dl className="space-y-3 text-sm">
              <div><dt className="text-muted">Order</dt><dd><Link href={`/orders/${d.orderId}`} className="font-mono text-xs text-brand-600 hover:underline">{shortId(d.orderId)}</Link></dd></div>
              <div><dt className="text-muted">Opened by</dt><dd>{party(d.openedBy)} · {formatDateTime(d.createdAt)}</dd></div>
              <div><dt className="text-muted">Traveler</dt><dd><Link href={`/users/${d.travelerId}`} className="text-brand-600 hover:underline">{shortId(d.travelerId)}</Link></dd></div>
              <div><dt className="text-muted">Requester</dt><dd><Link href={`/users/${d.requesterId}`} className="text-brand-600 hover:underline">{shortId(d.requesterId)}</Link></dd></div>
              <div><dt className="text-muted">Max refundable</dt><dd className="tabular font-semibold">{formatMoney(d.maxRefundable, d.currency)}</dd></div>
              <div><dt className="text-muted">Respond by</dt><dd>{formatDateTime(d.responseDueAt)}</dd></div>
              <div><dt className="text-muted">Assigned to</dt><dd>{d.assignedTo ? (d.assignedTo === me?.id ? "You" : shortId(d.assignedTo)) : "Unassigned"}</dd></div>
            </dl>
          </CardBody>
        </Card>
      </div>
    </>
  );
}
