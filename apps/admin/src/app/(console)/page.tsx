import type { Metadata } from "next";
import Link from "next/link";
import { Card, CardBody, CardHeader, CardTitle, PageHeader, Stat } from "@shipforme/ui";
import type { Dashboard, FraudStats, MetricPoint, Paged, Dispute, KycSubmission, Payout, ServiceHealth } from "@shipforme/api-client";
import { Bars } from "@/components/bars";
import { StatusBadge } from "@/components/status-badge";
import { formatMoney } from "@/lib/format";
import { sTry } from "@/lib/server-api";
import { currentRoles } from "@/lib/session-server";

export const metadata: Metadata = { title: "Dashboard" };

const count = (m: Record<string, number> | undefined, k: string) => (m?.[k] ?? 0).toLocaleString("en-GB");

export default async function DashboardPage() {
  const roles = await currentRoles();
  const isAdmin = roles.includes("admin");
  const names = "order.created,user.registered,order.completed";
  const [dash, series, health, kyc, disputes, overdue, payouts, fraud] = await Promise.all([
    sTry<Dashboard>("admin/dashboard"),
    sTry<Record<string, MetricPoint[]>>("admin/metrics", { names, days: 30 }),
    sTry<ServiceHealth[]>("admin/health"),
    sTry<Paged<KycSubmission>>("admin/kyc", { status: "Pending", pageSize: 1 }),
    sTry<Paged<Dispute>>("admin/disputes", { status: "Open", pageSize: 1 }),
    sTry<Paged<Dispute>>("admin/disputes", { overdue: true, pageSize: 1 }),
    isAdmin ? sTry<Paged<Payout>>("admin/payouts", { status: "Requested", pageSize: 1 }) : Promise.resolve(null),
    sTry<FraudStats>("admin/fraud/stats"),
  ]);

  const unhealthy = (health ?? []).filter((h) => h.status !== "Healthy" && h.status !== "Up");
  const openAlerts = Object.values(fraud?.openBySeverity ?? {}).reduce((a, b) => a + Number(b), 0);

  const queue = (label: string, value: number | undefined, href: string, tone?: "danger" | "brand") => (
    <Link href={href} className="block rounded-card focus-visible:outline-offset-4"><Stat label={label} value={value ?? "—"} tone={value ? tone : undefined} /></Link>
  );

  return (
    <>
      <PageHeader title="Dashboard" description="What needs attention, and how the marketplace is doing." />

      <section aria-label="Work queues" className="mb-8 grid gap-4 sm:grid-cols-2 lg:grid-cols-5">
        {queue("Verifications waiting", kyc?.total, "/kyc?status=Pending", "brand")}
        {queue("Open disputes", disputes?.total, "/disputes?status=Open", "brand")}
        {queue("Overdue disputes", overdue?.total, "/disputes?overdue=true", "danger")}
        {isAdmin && queue("Payout requests", payouts?.total, "/payouts?status=Requested", "brand")}
        {queue("Open fraud alerts", fraud ? openAlerts : undefined, "/fraud", openAlerts > 0 ? "danger" : undefined)}
      </section>

      {unhealthy.length > 0 && (
        <Card className="mb-8 border-danger-600/40 bg-danger-600/5">
          <CardBody className="flex flex-wrap items-center gap-3 p-4 text-sm">
            <strong className="text-danger-600">Service problems:</strong>
            {unhealthy.map((h) => <span key={h.service} className="inline-flex items-center gap-1.5">{h.service} <StatusBadge status={h.status} /></span>)}
            <Link href="/system" className="ms-auto font-semibold text-brand-600 hover:underline">Open system</Link>
          </CardBody>
        </Card>
      )}

      <section aria-label="Key numbers" className="mb-8 grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <Stat label="Orders today" value={count(dash?.today, "order.created")} hint={`${count(dash?.last7Days, "order.created")} in 7 days`} />
        <Stat label="Completed (30 days)" value={count(dash?.last30Days, "order.completed")} tone="success" />
        <Stat label="New users (30 days)" value={count(dash?.last30Days, "user.registered")} hint={`${count(dash?.today, "user.registered")} today`} />
        <Stat label="Disputes opened (30 days)" value={count(dash?.last30Days, "dispute.opened")} />
      </section>

      {isAdmin && dash && (
        <section aria-label="Money" className="mb-8 grid gap-4 sm:grid-cols-2">
          <Card><CardHeader><CardTitle>Order value, last 30 days</CardTitle></CardHeader><CardBody>
            {Object.keys(dash.gmvLast30Days).length === 0 ? <p className="text-sm text-muted">No orders yet.</p> : (
              <ul className="space-y-1">{Object.entries(dash.gmvLast30Days).map(([c, v]) => <li key={c} className="tabular text-xl font-bold">{formatMoney(v, c)}</li>)}</ul>
            )}
          </CardBody></Card>
          <Card><CardHeader><CardTitle>Platform revenue, last 30 days</CardTitle></CardHeader><CardBody>
            {Object.keys(dash.revenueLast30Days).length === 0 ? <p className="text-sm text-muted">No revenue yet.</p> : (
              <ul className="space-y-1">{Object.entries(dash.revenueLast30Days).map(([c, v]) => <li key={c} className="tabular text-xl font-bold text-success-600">{formatMoney(v, c)}</li>)}</ul>
            )}
          </CardBody></Card>
        </section>
      )}

      <section aria-label="Trends" className="grid gap-4 lg:grid-cols-3">
        {[["order.created", "Orders created"], ["order.completed", "Orders completed"], ["user.registered", "New users"]].map(([key, title]) => (
          <Card key={key}><CardHeader><CardTitle>{title}</CardTitle></CardHeader><CardBody>{series?.[key!] ? <Bars points={series[key!]!} label={title!} /> : <p className="text-sm text-muted">No data.</p>}</CardBody></Card>
        ))}
      </section>
    </>
  );
}
