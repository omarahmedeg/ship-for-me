import type { Metadata } from "next";
import Link from "next/link";
import { Alert, PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { Paged, Payout } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { FilterChips, Pager } from "@/components/pager";
import { RevealDestination } from "@/components/reveal-destination";
import { StatusBadge } from "@/components/status-badge";
import { first, formatDateTime, formatMoney, pageOf, shortId } from "@/lib/format";
import { sGet } from "@/lib/server-api";
import { currentRoles } from "@/lib/session-server";
import { redirect } from "next/navigation";

export const metadata: Metadata = { title: "Payouts" };

export default async function PayoutsPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  if (!(await currentRoles()).includes("admin")) redirect("/");
  const sp = await searchParams;
  const status = first(sp.status) ?? "Requested";
  const params = { ...sp, status };
  const data = await sGet<Paged<Payout>>("admin/payouts", { status: status === "all" ? undefined : status, page: pageOf(sp.page), pageSize: 25 });

  return (
    <>
      <PageHeader title="Payouts" description="Travelers withdraw their wallet balance here. Approve, send the money, then mark it paid with the transfer reference." />
      <Alert tone="info" className="mb-4">&quot;Review required&quot; payouts were flagged by the fraud rules (new account, large amount, changed destination). Reveal the destination and check the member before approving.</Alert>
      <div className="mb-4"><FilterChips basePath="/payouts" params={params} name="status" options={[{ value: "ReviewRequired", label: "Review required" }, { value: "Requested", label: "Requested" }, { value: "Approved", label: "Approved" }, { value: "Paid", label: "Paid" }, { value: "Rejected", label: "Rejected" }, { value: "all", label: "All" }]} /></div>
      <Table>
        <THead><TR><TH>Payout</TH><TH>Member</TH><TH className="text-end">Amount</TH><TH>Destination</TH><TH>Status</TH><TH>Actions</TH></TR></THead>
        <tbody>
          {data.items.map((p) => {
            const actionable = ["ReviewRequired", "Requested", "Approved"].includes(p.status);
            return (
              <TR key={p.id}>
                <TD><span className="font-mono text-xs">{shortId(p.id)}</span><div className="text-xs text-muted">{formatDateTime(p.createdAt)}</div></TD>
                <TD><Link href={`/users/${p.userId}`} className="font-mono text-xs text-brand-600 hover:underline">{shortId(p.userId)}</Link></TD>
                <TD className="tabular text-end font-semibold">{formatMoney(p.amount, p.currency)}</TD>
                <TD>{p.status === "Paid" || p.status === "Rejected" ? <span className="font-mono text-xs text-muted">{p.destination}</span> : <RevealDestination payoutId={p.id} hint={p.destination} />}<div className="text-xs text-muted">{p.method.replace(/_/g, " ")}</div></TD>
                <TD><StatusBadge status={p.status} />{p.externalReference && <div className="mt-1 font-mono text-[11px] text-muted">{p.externalReference}</div>}{p.note && <div className="mt-1 max-w-48 text-xs text-muted">{p.note}</div>}</TD>
                <TD>
                  {actionable && (
                    <div className="flex flex-wrap gap-1.5">
                      {p.status !== "Approved" && <ConfirmAction label="Approve" variant="secondary" title="Approve this payout?" description="Confirm you've reviewed the destination. Then send the money and mark it paid." path={`admin/payouts/${p.id}/approve`} successMessage="Approved" />}
                      <ConfirmAction label="Mark paid" variant="primary" title="Mark as paid?" description="Only after the transfer has actually been sent. The wallet balance is settled." path={`admin/payouts/${p.id}/paid`} extraField={{ name: "reference", label: "Transfer reference", required: true }} successMessage="Marked paid" />
                      <ConfirmAction label="Reject" title="Reject this payout?" description="The amount returns to the member's wallet. They see your reason." path={`admin/payouts/${p.id}/reject`} reasonField="reason" successMessage="Rejected" />
                    </div>
                  )}
                </TD>
              </TR>
            );
          })}
          {data.items.length === 0 && <TR><TD colSpan={6} className="py-10 text-center text-muted">No payouts here.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/payouts" params={params} page={data.page} pageSize={data.pageSize} total={data.total} />
    </>
  );
}
