import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Alert, Badge, Card, CardBody, CardHeader, CardTitle, PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { AdminUser, Order, Paged, Profile, UserRisk } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { RoleForm } from "@/components/role-form";
import { StatusBadge } from "@/components/status-badge";
import { formatDateTime, formatMoney, shortId, toNumber } from "@/lib/format";
import { sGetOrNull, sTry } from "@/lib/server-api";
import { currentRoles } from "@/lib/session-server";

export const metadata: Metadata = { title: "User" };

export default async function UserPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const [user, roles] = await Promise.all([sGetOrNull<AdminUser>(`admin/users/${id}`), currentRoles()]);
  if (!user) notFound();
  const [profile, risk, orders] = await Promise.all([
    sTry<Profile>(`profiles/${id}`),
    sTry<UserRisk>(`admin/fraud/users/${id}`),
    sTry<Paged<Order>>("admin/orders", { userId: id, pageSize: 10 }),
  ]);
  const isAdmin = roles.includes("admin");
  const role = user.roles.find((r) => r !== "user") ?? "user";

  return (
    <>
      <PageHeader
        title={user.fullName}
        description={user.email}
        actions={user.isBlocked
          ? <ConfirmAction label="Unblock" variant="primary" title="Unblock this user?" description="They'll be able to sign in and use the marketplace again." path={`admin/users/${id}/unblock`} successMessage="User unblocked" />
          : <ConfirmAction label="Block user" title="Block this user?" description="They are signed out everywhere and can't sign in. Open orders are not cancelled automatically." path={`admin/users/${id}/block`} reasonField="reason" successMessage="User blocked" />}
      />

      {user.isBlocked && <Alert tone="danger" className="mb-6" title="Blocked">{user.blockedReason ?? "No reason recorded."}</Alert>}

      <div className="grid gap-6 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader><CardTitle>Account</CardTitle></CardHeader>
          <CardBody>
            <dl className="grid gap-x-8 gap-y-3 text-sm sm:grid-cols-2">
              <div><dt className="text-muted">User ID</dt><dd className="font-mono text-xs">{user.id}</dd></div>
              <div><dt className="text-muted">Phone</dt><dd>{user.phone ?? "—"} {user.phone && (user.phoneConfirmed ? <Badge tone="success">Verified</Badge> : <Badge tone="warning">Unverified</Badge>)}</dd></div>
              <div><dt className="text-muted">Email</dt><dd>{user.emailConfirmed ? "Confirmed" : "Not confirmed"}</dd></div>
              <div><dt className="text-muted">Two-step verification</dt><dd>{user.twoFactorEnabled ? "On" : "Off"}</dd></div>
              <div><dt className="text-muted">Joined</dt><dd>{formatDateTime(user.createdAt)}</dd></div>
              <div><dt className="text-muted">Last sign-in</dt><dd>{formatDateTime(user.lastLoginAt)}</dd></div>
              <div><dt className="text-muted">Identity verification</dt><dd>{profile ? <StatusBadge status={profile.kycStatus} /> : "—"}</dd></div>
              <div><dt className="text-muted">Trust score</dt><dd className="tabular">{profile ? toNumber(profile.trustScore) : "—"}</dd></div>
              <div><dt className="text-muted">Rating</dt><dd className="tabular">{profile ? `${toNumber(profile.averageRating).toFixed(1)} (${toNumber(profile.ratingCount)})` : "—"}</dd></div>
              <div><dt className="text-muted">Completed orders</dt><dd className="tabular">{profile ? toNumber(profile.completedOrders) : "—"}</dd></div>
            </dl>
            {isAdmin && <div className="mt-6 border-t border-line pt-4"><p className="mb-2 text-sm font-semibold">Role</p><RoleForm userId={id} current={role} /></div>}
          </CardBody>
        </Card>

        <Card>
          <CardHeader><CardTitle>Risk</CardTitle></CardHeader>
          <CardBody>
            {risk ? (
              <>
                <p className="tabular font-display text-4xl font-extrabold">{toNumber(risk.score)}</p>
                <p className="text-sm text-muted">{toNumber(risk.alertCount)} alert{toNumber(risk.alertCount) === 1 ? "" : "s"}</p>
                <ul className="mt-3 space-y-2 text-sm">
                  {risk.alerts.slice(0, 5).map((a) => <li key={a.id} className="flex items-center justify-between gap-2"><span className="truncate">{a.rule}</span><StatusBadge status={a.severity} /></li>)}
                </ul>
                <Link href={`/fraud?userId=${id}`} className="mt-3 inline-block text-sm font-semibold text-brand-600 hover:underline">All alerts</Link>
              </>
            ) : <p className="text-sm text-muted">No risk data.</p>}
          </CardBody>
        </Card>
      </div>

      <h2 className="mb-3 mt-8 text-lg font-semibold">Recent orders</h2>
      <Table>
        <THead><TR><TH>Order</TH><TH>Role</TH><TH>Total</TH><TH>Status</TH><TH>Created</TH></TR></THead>
        <tbody>
          {(orders?.items ?? []).map((o) => (
            <TR key={o.id}>
              <TD><Link href={`/orders/${o.id}`} className="font-mono text-xs text-brand-600 hover:underline">{shortId(o.id)}</Link></TD>
              <TD>{o.travelerId === id ? "Traveler" : "Requester"}</TD>
              <TD className="tabular">{formatMoney(toNumber(o.itemPrice) + toNumber(o.reward), o.currency)}</TD>
              <TD><StatusBadge status={o.status} /></TD>
              <TD className="text-muted">{formatDateTime(o.createdAt)}</TD>
            </TR>
          ))}
          {(orders?.items.length ?? 0) === 0 && <TR><TD colSpan={5} className="py-8 text-center text-muted">No orders.</TD></TR>}
        </tbody>
      </Table>
    </>
  );
}
