import type { Metadata } from "next";
import { redirect } from "next/navigation";
import { Button, Input, PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { AuditRecord, Paged } from "@shipforme/api-client";
import Link from "next/link";
import { Pager } from "@/components/pager";
import { first, formatDateTime, pageOf, shortId } from "@/lib/format";
import { sGet } from "@/lib/server-api";
import { currentRoles } from "@/lib/session-server";

export const metadata: Metadata = { title: "Audit log" };

export default async function AuditPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  if (!(await currentRoles()).includes("admin")) redirect("/");
  const sp = await searchParams;
  const q = { actorId: first(sp.actorId), action: first(sp.action), entityType: first(sp.entityType), entityId: first(sp.entityId), from: first(sp.from), to: first(sp.to) };
  const data = await sGet<Paged<AuditRecord>>("admin/audit", { ...q, page: pageOf(sp.page), pageSize: 50 });

  return (
    <>
      <PageHeader title="Audit log" description="Who did what, across every service. Append-only." />
      <form className="mb-4 grid gap-2 sm:grid-cols-3 lg:grid-cols-6" role="search">
        <Input name="action" defaultValue={q.action} placeholder="Action prefix, e.g. payout." aria-label="Action" />
        <Input name="entityType" defaultValue={q.entityType} placeholder="Entity type" aria-label="Entity type" />
        <Input name="entityId" defaultValue={q.entityId} placeholder="Entity ID" aria-label="Entity ID" className="font-mono text-xs" />
        <Input name="actorId" defaultValue={q.actorId} placeholder="Actor user ID" aria-label="Actor ID" className="font-mono text-xs" />
        <Input name="from" type="date" defaultValue={q.from} aria-label="From date" />
        <div className="flex gap-2"><Input name="to" type="date" defaultValue={q.to} aria-label="To date" /><Button type="submit" variant="secondary">Filter</Button></div>
      </form>
      <Table>
        <THead><TR><TH>When</TH><TH>Action</TH><TH>Entity</TH><TH>Actor</TH><TH>Data</TH></TR></THead>
        <tbody>
          {data.items.map((a) => (
            <TR key={a.id}>
              <TD className="whitespace-nowrap text-muted">{formatDateTime(a.at)}</TD>
              <TD><span className="font-semibold">{a.action}</span><div className="text-xs text-muted">{a.service}</div></TD>
              <TD className="text-xs">{a.entityType}<div className="font-mono text-muted">{shortId(a.entityId)}</div></TD>
              <TD className="text-xs">{a.actorId ? <Link href={`/users/${a.actorId}`} className="font-mono text-brand-600 hover:underline">{shortId(a.actorId)}</Link> : <span className="text-muted">system</span>}{a.actorRole && <div className="text-muted">{a.actorRole}</div>}</TD>
              <TD className="max-w-md"><code className="line-clamp-2 break-all text-[11px] text-ink-soft" title={a.data ? JSON.stringify(a.data) : undefined}>{a.data ? JSON.stringify(a.data) : ""}</code></TD>
            </TR>
          ))}
          {data.items.length === 0 && <TR><TD colSpan={5} className="py-10 text-center text-muted">No records.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/audit" params={sp} page={data.page} pageSize={data.pageSize} total={data.total} />
    </>
  );
}
