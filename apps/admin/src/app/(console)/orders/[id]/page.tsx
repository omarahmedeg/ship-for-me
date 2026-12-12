import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Alert, Card, CardBody, CardHeader, CardTitle, PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { LedgerEntry, OrderDetail } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { SecureFile } from "@/components/secure-file";
import { StatusBadge } from "@/components/status-badge";
import { formatDateTime, formatMoney, shortId, toNumber } from "@/lib/format";
import { sGetOrNull, sTry } from "@/lib/server-api";
import { currentRoles } from "@/lib/session-server";

export const metadata: Metadata = { title: "Order" };

const CANCELLABLE = new Set(["AwaitingPayment", "Funded", "ItemPurchased", "OnHold"]);

export default async function OrderPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const [detail, ledger, roles] = await Promise.all([sGetOrNull<OrderDetail>(`admin/orders/${id}`), sTry<LedgerEntry[]>(`admin/payments/${id}/ledger`), currentRoles()]);
  if (!detail) notFound();
  const { order: o, timeline } = detail;
  const isAdmin = roles.includes("admin");
  const paid = !["AwaitingPayment", "Cancelled"].includes(o.status);

  return (
    <>
      <PageHeader
        title={`Order ${shortId(o.id)}`}
        description={`Created ${formatDateTime(o.createdAt)}`}
        actions={
          <>
            {o.status === "OnHold"
              ? <ConfirmAction label="Release hold" variant="primary" title="Release the hold?" description="The order returns to the state it was in before it was held." path={`admin/orders/${id}/release-hold`} successMessage="Hold released" />
              : !["Completed", "Cancelled", "Refunded"].includes(o.status) && <ConfirmAction label="Place on hold" variant="secondary" title="Put this order on hold?" description="Freezes progress and payout while you investigate. Both parties are notified." path={`admin/orders/${id}/hold`} reasonField="reason" successMessage="Order on hold" />}
            {CANCELLABLE.has(o.status) && <ConfirmAction label="Cancel order" title="Cancel this order?" description="If it was paid, the requester is refunded. This can't be undone." path={`admin/orders/${id}/cancel`} reasonField="reason" successMessage="Order cancelled" />}
            {isAdmin && paid && o.status !== "Refunded" && <ConfirmAction label="Refund" title="Refund the requester?" description="Refunds the payment through Stripe and reverses the ledger. Use for completed or disputed orders that need money back." path={`admin/payments/${id}/refund`} reasonField="reason" successMessage="Refund issued" />}
          </>
        }
      />

      {o.cancelReason && <Alert tone="warning" className="mb-6" title="Cancel / hold reason">{o.cancelReason}</Alert>}

      <div className="grid gap-6 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader className="flex-row items-center justify-between"><CardTitle>Details</CardTitle><StatusBadge status={o.status} /></CardHeader>
          <CardBody>
            <dl className="grid gap-x-8 gap-y-3 text-sm sm:grid-cols-2">
              <div><dt className="text-muted">Item price</dt><dd className="tabular font-semibold">{formatMoney(o.itemPrice, o.currency)}</dd></div>
              <div><dt className="text-muted">Traveler reward</dt><dd className="tabular font-semibold">{formatMoney(o.reward, o.currency)}</dd></div>
              <div><dt className="text-muted">Weight</dt><dd className="tabular">{toNumber(o.weightKg)} kg</dd></div>
              <div><dt className="text-muted">Payment deadline</dt><dd>{formatDateTime(o.paymentDeadline)}</dd></div>
              <div><dt className="text-muted">Requester</dt><dd><Link href={`/users/${o.requesterId}`} className="text-brand-600 hover:underline">{shortId(o.requesterId)}</Link></dd></div>
              <div><dt className="text-muted">Traveler</dt><dd><Link href={`/users/${o.travelerId}`} className="text-brand-600 hover:underline">{shortId(o.travelerId)}</Link></dd></div>
              <div><dt className="text-muted">Funded</dt><dd>{formatDateTime(o.fundedAt)}</dd></div>
              <div><dt className="text-muted">Delivered</dt><dd>{formatDateTime(o.deliveredAt)}</dd></div>
              <div><dt className="text-muted">Auto-confirms</dt><dd>{formatDateTime(o.autoConfirmAt)}</dd></div>
              <div><dt className="text-muted">Completed</dt><dd>{formatDateTime(o.completedAt)}</dd></div>
              <div><dt className="text-muted">Request</dt><dd className="font-mono text-xs">{shortId(o.requestId)}</dd></div>
              <div><dt className="text-muted">Trip</dt><dd className="font-mono text-xs">{shortId(o.tripId)}</dd></div>
            </dl>
            {o.purchaseReceiptFileId && <div className="mt-6 max-w-xs"><SecureFile fileId={o.purchaseReceiptFileId} label="Purchase receipt" /></div>}
          </CardBody>
        </Card>

        <Card>
          <CardHeader><CardTitle>Timeline</CardTitle></CardHeader>
          <CardBody>
            <ol className="relative space-y-4 border-s border-line ps-5">
              {timeline.map((t, i) => (
                <li key={i} className="relative text-sm">
                  <span className="absolute -start-[1.65rem] top-1.5 size-2.5 rounded-full bg-brand-600" aria-hidden />
                  <p className="font-semibold">{t.type.replace(/([a-z])([A-Z])/g, "$1 $2")}</p>
                  {t.note && <p className="text-ink-soft">{t.note}</p>}
                  <p className="text-xs text-muted">{formatDateTime(t.at)}{t.actorId ? ` · ${shortId(t.actorId)}` : ""}</p>
                </li>
              ))}
            </ol>
          </CardBody>
        </Card>
      </div>

      <h2 className="mb-3 mt-8 text-lg font-semibold">Ledger</h2>
      {ledger && ledger.length > 0 ? (
        <Table>
          <THead><TR><TH>When</TH><TH>Event</TH><TH>Account</TH><TH className="text-end">Amount</TH></TR></THead>
          <tbody>
            {ledger.map((e, i) => (
              <TR key={i}>
                <TD className="text-muted">{formatDateTime(e.at)}</TD>
                <TD>{e.type}<div className="font-mono text-[11px] text-muted">{e.reference}</div></TD>
                <TD className="font-mono text-xs">{e.account.replace(/:([0-9a-f]{8})[0-9a-f]{24}/, ":$1…")}</TD>
                <TD className={`tabular text-end font-semibold ${e.amount < 0 ? "text-danger-600" : "text-success-600"}`}>{formatMoney(e.amount, e.currency)}</TD>
              </TR>
            ))}
          </tbody>
        </Table>
      ) : <p className="text-sm text-muted">No ledger entries yet.</p>}
    </>
  );
}
