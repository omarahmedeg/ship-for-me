import type { Metadata } from "next";
import Link from "next/link";
import { PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { KycSubmission, Paged } from "@shipforme/api-client";
import { FilterChips, Pager } from "@/components/pager";
import { StatusBadge } from "@/components/status-badge";
import { first, formatDateTime, pageOf, relative } from "@/lib/format";
import { sGet } from "@/lib/server-api";

export const metadata: Metadata = { title: "Verification" };

export default async function KycQueue({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const status = first(sp.status) ?? "Pending";
  const data = await sGet<Paged<KycSubmission>>("admin/kyc", { status, page: pageOf(sp.page), pageSize: 25 });
  const params = { ...sp, status };

  return (
    <>
      <PageHeader title="Identity verification" description="Oldest first. Compare the document with the selfie and check the details match the account." />
      <div className="mb-4"><FilterChips basePath="/kyc" params={params} name="status" options={["Pending", "Approved", "Rejected"].map((s) => ({ value: s, label: s }))} /></div>
      <Table>
        <THead><TR><TH>Member</TH><TH>Document</TH><TH>Submitted</TH><TH>Status</TH></TR></THead>
        <tbody>
          {data.items.map((k) => (
            <TR key={k.id}>
              <TD><Link href={`/kyc/${k.id}`} className="font-semibold text-brand-600 hover:underline">{k.fullName}</Link><div className="text-xs text-muted">{k.email}</div></TD>
              <TD>{k.documentType} · {k.countryOfIssue} · …{k.documentNumberLast4}</TD>
              <TD className="text-muted" title={formatDateTime(k.submittedAt)}>{relative(k.submittedAt)}</TD>
              <TD><StatusBadge status={k.status} /></TD>
            </TR>
          ))}
          {data.items.length === 0 && <TR><TD colSpan={4} className="py-10 text-center text-muted">Nothing here.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/kyc" params={params} page={data.page} pageSize={data.pageSize} total={data.total} />
    </>
  );
}
