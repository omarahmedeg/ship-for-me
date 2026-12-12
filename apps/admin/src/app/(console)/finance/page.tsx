import type { Metadata } from "next";
import Link from "next/link";
import { redirect } from "next/navigation";
import { Alert, Card, CardBody, CardHeader, CardTitle, PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { FinanceSummary, Paged, Payment } from "@shipforme/api-client";
import { FilterChips, Pager } from "@/components/pager";
import { StatusBadge } from "@/components/status-badge";
import { first, formatDateTime, formatMoney, pageOf, shortId } from "@/lib/format";
import { sGet } from "@/lib/server-api";
import { currentRoles } from "@/lib/session-server";

export const metadata: Metadata = { title: "Ledger & revenue" };

export default async function FinancePage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  if (!(await currentRoles()).includes("admin")) redirect("/");
  const sp = await searchParams;
  const [summary, payments] = await Promise.all([
    sGet<FinanceSummary>("admin/finance/summary"),
    sGet<Paged<Payment>>("admin/payments", { status: first(sp.status), page: pageOf(sp.page), pageSize: 25 }),
  ]);

  return (
    <>
      <PageHeader title="Ledger & revenue" description="Every movement is a balanced double-entry transaction. The check below must always read balanced." />
      {summary.balanced ? <Alert tone="success" className="mb-6" title="Ledger balanced">All transactions sum to zero in every currency.</Alert> : <Alert tone="danger" className="mb-6" title="Ledger imbalance">The ledger does not sum to zero. Stop payouts and investigate immediately.</Alert>}

      <div className="mb-8 grid gap-4 lg:grid-cols-2">
        {summary.currencies.map((c) => (
          <Card key={c.currency}>
            <CardHeader><CardTitle>{c.currency}</CardTitle></CardHeader>
            <CardBody>
              <dl className="grid grid-cols-2 gap-4 text-sm">
                <div><dt className="text-muted">Platform revenue</dt><dd className="tabular text-xl font-bold text-success-600">{formatMoney(c.platformRevenue, c.currency)}</dd></div>
                <div><dt className="text-muted">In escrow</dt><dd className="tabular text-xl font-bold">{formatMoney(c.escrow, c.currency)}</dd></div>
                <div><dt className="text-muted">In member wallets</dt><dd className="tabular font-semibold">{formatMoney(c.wallets, c.currency)}</dd></div>
                <div><dt className="text-muted">Payouts pending</dt><dd className="tabular font-semibold">{formatMoney(c.payoutsPending, c.currency)}</dd></div>
                <div className="col-span-2"><dt className="text-muted">Imbalance</dt><dd className={`tabular font-semibold ${Number(c.imbalance) !== 0 ? "text-danger-600" : ""}`}>{formatMoney(c.imbalance, c.currency)}</dd></div>
              </dl>
            </CardBody>
          </Card>
        ))}
        {summary.currencies.length === 0 && <p className="text-sm text-muted">No money has moved yet.</p>}
      </div>

      <h2 className="mb-3 text-lg font-semibold">Payments</h2>
      <div className="mb-4"><FilterChips basePath="/finance" params={sp} name="status" options={[{ value: "", label: "All" }, ...["Pending", "Held", "Released", "Refunded", "Split", "Cancelled"].map((s) => ({ value: s, label: s }))]} /></div>
      <Table>
        <THead><TR><TH>Order</TH><TH className="text-end">Total</TH><TH className="text-end">Fee</TH><TH className="text-end">Commission</TH><TH className="text-end">Refunded</TH><TH>Status</TH><TH>Held</TH></TR></THead>
        <tbody>
          {payments.items.map((p) => (
            <TR key={p.orderId}>
              <TD><Link href={`/orders/${p.orderId}`} className="font-mono text-xs font-semibold text-brand-600 hover:underline">{shortId(p.orderId)}</Link></TD>
              <TD className="tabular text-end font-semibold">{formatMoney(p.total, p.currency)}</TD>
              <TD className="tabular text-end">{formatMoney(p.serviceFee, p.currency)}</TD>
              <TD className="tabular text-end">{formatMoney(p.travelerCommission, p.currency)}</TD>
              <TD className="tabular text-end">{Number(p.refundedAmount) > 0 ? formatMoney(p.refundedAmount, p.currency) : "—"}</TD>
              <TD><StatusBadge status={p.status} />{p.lastError && <div className="mt-1 max-w-48 truncate text-xs text-danger-600" title={p.lastError}>{p.lastError}</div>}</TD>
              <TD className="text-muted">{formatDateTime(p.heldAt)}</TD>
            </TR>
          ))}
          {payments.items.length === 0 && <TR><TD colSpan={7} className="py-10 text-center text-muted">No payments.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/finance" params={sp} page={payments.page} pageSize={payments.pageSize} total={payments.total} />
    </>
  );
}
