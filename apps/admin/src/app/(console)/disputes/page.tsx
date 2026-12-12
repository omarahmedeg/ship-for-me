import type { Metadata } from "next";
import Link from "next/link";
import { Badge, PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { Dispute, Paged } from "@shipforme/api-client";
import { FilterChips, Pager } from "@/components/pager";
import { StatusBadge } from "@/components/status-badge";
import { first, formatDateTime, formatMoney, pageOf, relative, shortId, toNumber } from "@/lib/format";
import { sGet } from "@/lib/server-api";
import { getStaff } from "@/lib/session-server";

export const metadata: Metadata = { title: "Disputes" };

export default async function DisputesPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const me = await getStaff();
  const status = first(sp.status);
  const overdue = first(sp.overdue) === "true";
  const mine = first(sp.assigned) === "me";
  const data = await sGet<Paged<Dispute>>("admin/disputes", { status, overdue: overdue || undefined, assignedTo: mine ? me?.id : undefined, page: pageOf(sp.page), pageSize: 25 });

  return (
    <>
      <PageHeader title="Disputes" description="Parties are promised a response within 72 hours. Overdue cases are flagged." />
      <div className="mb-3"><FilterChips basePath="/disputes" params={sp} name="status" options={[{ value: "", label: "All" }, { value: "Open", label: "Open" }, { value: "UnderReview", label: "Under review" }, { value: "Resolved", label: "Resolved" }]} /></div>
      <div className="mb-4"><FilterChips basePath="/disputes" params={sp} name="overdue" options={[{ value: "", label: "Any deadline" }, { value: "true", label: "Overdue only" }]} /></div>
      <div className="mb-4"><FilterChips basePath="/disputes" params={sp} name="assigned" options={[{ value: "", label: "Anyone" }, { value: "me", label: "Assigned to me" }]} /></div>
      <Table>
        <THead><TR><TH>Dispute</TH><TH>Reason</TH><TH>At stake</TH><TH>Due</TH><TH>Assignee</TH><TH>Status</TH></TR></THead>
        <tbody>
          {data.items.map((d) => (
            <TR key={d.id}>
              <TD><Link href={`/disputes/${d.id}`} className="font-mono text-xs font-semibold text-brand-600 hover:underline">{shortId(d.id)}</Link><div className="text-xs text-muted">{formatDateTime(d.createdAt)}</div></TD>
              <TD>{d.reason.replace(/_/g, " ")}</TD>
              <TD className="tabular">{formatMoney(toNumber(d.maxRefundable), d.currency)}</TD>
              <TD>{d.status === "Resolved" ? "—" : d.overdue ? <Badge tone="danger">Overdue {relative(d.responseDueAt)}</Badge> : relative(d.responseDueAt)}</TD>
              <TD className="text-muted">{d.assignedTo ? (d.assignedTo === me?.id ? "You" : shortId(d.assignedTo)) : "Unassigned"}</TD>
              <TD><StatusBadge status={d.status} /></TD>
            </TR>
          ))}
          {data.items.length === 0 && <TR><TD colSpan={6} className="py-10 text-center text-muted">No disputes match.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/disputes" params={sp} page={data.page} pageSize={data.pageSize} total={data.total} />
    </>
  );
}
