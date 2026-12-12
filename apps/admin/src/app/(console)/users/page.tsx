import type { Metadata } from "next";
import Link from "next/link";
import { Badge, Button, Input, PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { AdminUser, Paged } from "@shipforme/api-client";
import { FilterChips, Pager } from "@/components/pager";
import { first, formatDateTime, pageOf, relative } from "@/lib/format";
import { sGet } from "@/lib/server-api";

export const metadata: Metadata = { title: "Users" };

export default async function UsersPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const search = first(sp.search);
  const status = first(sp.status);
  const data = await sGet<Paged<AdminUser>>("admin/users", { search, status, page: pageOf(sp.page), pageSize: 25 });

  return (
    <>
      <PageHeader title="Users" description="Search by name or email." />
      <form className="mb-4 flex gap-2" role="search">
        <Input name="search" defaultValue={search} placeholder="Name or email" aria-label="Search users" className="max-w-sm" />
        {status && <input type="hidden" name="status" value={status} />}
        <Button type="submit" variant="secondary">Search</Button>
      </form>
      <div className="mb-4"><FilterChips basePath="/users" params={sp} name="status" options={[{ value: "", label: "All" }, { value: "active", label: "Active" }, { value: "blocked", label: "Blocked" }, { value: "unverified", label: "Email unconfirmed" }]} /></div>
      <Table>
        <THead><TR><TH>User</TH><TH>Roles</TH><TH>Security</TH><TH>Joined</TH><TH>Last sign-in</TH></TR></THead>
        <tbody>
          {data.items.map((u) => (
            <TR key={u.id}>
              <TD><Link href={`/users/${u.id}`} className="font-semibold text-brand-600 hover:underline">{u.fullName}</Link><div className="text-xs text-muted">{u.email}</div></TD>
              <TD>{u.roles.join(", ") || "User"}</TD>
              <TD className="space-x-1">
                {u.isBlocked && <Badge tone="danger">Blocked</Badge>}
                {!u.emailConfirmed && <Badge tone="warning">Email unconfirmed</Badge>}
                {u.twoFactorEnabled && <Badge tone="success">2FA</Badge>}
              </TD>
              <TD className="text-muted">{formatDateTime(u.createdAt)}</TD>
              <TD className="text-muted">{u.lastLoginAt ? relative(u.lastLoginAt) : "Never"}</TD>
            </TR>
          ))}
          {data.items.length === 0 && <TR><TD colSpan={5} className="py-10 text-center text-muted">No users match.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/users" params={sp} page={data.page} pageSize={data.pageSize} total={data.total} />
    </>
  );
}
