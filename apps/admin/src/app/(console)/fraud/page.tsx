import type { Metadata } from "next";
import Link from "next/link";
import { Card, CardBody, CardHeader, CardTitle, PageHeader, Stat, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { BlockEntry, FraudAlert, FraudStats, Paged } from "@shipforme/api-client";
import { BlocklistForm } from "@/components/blocklist-form";
import { ConfirmAction } from "@/components/confirm-action";
import { FilterChips, Pager } from "@/components/pager";
import { StatusBadge } from "@/components/status-badge";
import { first, formatDateTime, pageOf, relative, shortId } from "@/lib/format";
import { sGet, sTry } from "@/lib/server-api";
import { currentRoles } from "@/lib/session-server";

export const metadata: Metadata = { title: "Fraud & risk" };

export default async function FraudPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const isAdmin = (await currentRoles()).includes("admin");
  const status = first(sp.status) ?? "Open";
  const params = { ...sp, status };
  const [stats, alerts, blocks] = await Promise.all([
    sTry<FraudStats>("admin/fraud/stats"),
    sGet<Paged<FraudAlert>>("admin/fraud/alerts", { status: status === "all" ? undefined : status, severity: first(sp.severity), userId: first(sp.userId), page: pageOf(sp.page), pageSize: 25 }),
    sTry<BlockEntry[]>("admin/fraud/blocklist"),
  ]);
  const open = stats?.openBySeverity ?? {};

  return (
    <>
      <PageHeader title="Fraud & risk" description="Rule-based signals from signups, logins, payments, payouts and chat. Confirm real fraud, dismiss false alarms." />

      <section className="mb-8 grid gap-4 sm:grid-cols-2 lg:grid-cols-5" aria-label="Open alerts by severity">
        {["Critical", "High", "Medium", "Low"].map((s) => <Stat key={s} label={`${s} open`} value={Number(open[s] ?? open[s.toLowerCase()] ?? 0)} tone={s === "Critical" || s === "High" ? (Number(open[s] ?? 0) > 0 ? "danger" : undefined) : undefined} />)}
        <Stat label="Risky users" value={Number(stats?.riskyUsers ?? 0)} hint={`${Number(stats?.alertsLast7Days ?? 0)} alerts in 7 days`} />
      </section>

      <div className="mb-3 flex flex-wrap gap-x-6 gap-y-2">
        <FilterChips basePath="/fraud" params={params} name="status" options={[{ value: "Open", label: "Open" }, { value: "Confirmed", label: "Confirmed" }, { value: "Dismissed", label: "Dismissed" }, { value: "all", label: "All" }]} />
        <FilterChips basePath="/fraud" params={params} name="severity" options={[{ value: "", label: "Any severity" }, ...["Critical", "High", "Medium", "Low"].map((s) => ({ value: s, label: s }))]} />
      </div>
      {first(sp.userId) && <p className="mb-3 text-sm text-muted">Showing alerts for user <Link className="font-mono text-brand-600 hover:underline" href={`/users/${first(sp.userId)}`}>{shortId(first(sp.userId))}</Link>. <Link href="/fraud" className="text-brand-600 hover:underline">Clear</Link></p>}

      <Table>
        <THead><TR><TH>Rule</TH><TH>Severity</TH><TH>Details</TH><TH>User / order</TH><TH>When</TH><TH>Actions</TH></TR></THead>
        <tbody>
          {alerts.items.map((a) => (
            <TR key={a.id}>
              <TD className="font-semibold">{a.rule.replace(/_/g, " ")}<div className="text-xs font-normal text-muted">+{Number(a.scoreDelta)} risk</div></TD>
              <TD><StatusBadge status={a.severity} /></TD>
              <TD className="max-w-sm text-ink-soft">{a.details}{a.ipAddress && <div className="font-mono text-xs text-muted">{a.ipAddress}</div>}{a.reviewNote && <div className="mt-1 text-xs italic text-muted">Note: {a.reviewNote}</div>}</TD>
              <TD className="space-y-0.5 text-xs">
                {a.userId && <div><Link href={`/users/${a.userId}`} className="font-mono text-brand-600 hover:underline">{shortId(a.userId)}</Link></div>}
                {a.orderId && <div><Link href={`/orders/${a.orderId}`} className="font-mono text-brand-600 hover:underline">order {shortId(a.orderId)}</Link></div>}
              </TD>
              <TD className="text-muted" title={formatDateTime(a.createdAt)}>{relative(a.createdAt)}</TD>
              <TD>
                {a.status === "Open" ? (
                  <div className="flex flex-wrap gap-1.5">
                    <ConfirmAction label="Dismiss" variant="secondary" title="Dismiss as a false alarm?" description="Lowers the member's risk score." path={`admin/fraud/alerts/${a.id}/dismiss`} reasonField="note" reasonRequired={false} successMessage="Dismissed" />
                    <ConfirmAction label="Confirm" title="Confirm as fraud?" description="Raises the risk score and may trigger holds on their orders and payouts." path={`admin/fraud/alerts/${a.id}/confirm`} reasonField="note" reasonRequired={false} successMessage="Confirmed" />
                    {a.userId && <ConfirmAction label="Confirm + block" title="Confirm fraud and block the user?" description="Signs them out everywhere and blocks future sign-ins." path={`admin/fraud/alerts/${a.id}/confirm`} body={{ block: true }} reasonField="note" reasonRequired={false} successMessage="Confirmed and blocked" />}
                  </div>
                ) : <StatusBadge status={a.status} />}
              </TD>
            </TR>
          ))}
          {alerts.items.length === 0 && <TR><TD colSpan={6} className="py-10 text-center text-muted">No alerts.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/fraud" params={params} page={alerts.page} pageSize={alerts.pageSize} total={alerts.total} />

      <Card className="mt-10">
        <CardHeader><CardTitle>Blocklist</CardTitle></CardHeader>
        <CardBody className="space-y-5">
          <p className="text-sm text-muted">Blocked IP addresses and devices can&apos;t register or sign in. Prefer expiring entries: shared and mobile IPs change hands.</p>
          {isAdmin && <BlocklistForm />}
          <Table>
            <THead><TR><TH>Type</TH><TH>Value</TH><TH>Reason</TH><TH>Expires</TH><TH>Added</TH>{isAdmin && <TH />}</TR></THead>
            <tbody>
              {(blocks ?? []).map((b) => (
                <TR key={b.id}>
                  <TD className="uppercase">{b.kind}</TD>
                  <TD className="font-mono text-xs">{b.value}</TD>
                  <TD>{b.reason}</TD>
                  <TD className="text-muted">{b.expiresAt ? formatDateTime(b.expiresAt) : "Never"}</TD>
                  <TD className="text-muted">{formatDateTime(b.createdAt)}</TD>
                  {isAdmin && <TD><ConfirmAction label="Remove" variant="secondary" method="DELETE" title="Remove from the blocklist?" path={`admin/fraud/blocklist/${b.id}`} successMessage="Removed" /></TD>}
                </TR>
              ))}
              {(blocks ?? []).length === 0 && <TR><TD colSpan={6} className="py-6 text-center text-muted">The blocklist is empty.</TD></TR>}
            </tbody>
          </Table>
        </CardBody>
      </Card>
    </>
  );
}
