import type { Metadata } from "next";
import Link from "next/link";
import { Button, Input, PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { Order, Paged } from "@shipforme/api-client";
import { FilterChips, Pager } from "@/components/pager";
import { StatusBadge } from "@/components/status-badge";
import { first, formatDateTime, formatMoney, pageOf, shortId, toNumber } from "@/lib/format";
import { sGet } from "@/lib/server-api";

export const metadata: Metadata = { title: "Orders" };
const STATUSES = ["AwaitingPayment", "Funded", "ItemPurchased", "InTransit", "Delivered", "Completed", "Cancelled", "Disputed", "Refunded", "OnHold"];

export default async function OrdersPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const userId = first(sp.userId);
  const data = await sGet<Paged<Order>>("admin/orders", { status: first(sp.status), userId, page: pageOf(sp.page), pageSize: 25 });

  return (
    <>
      <PageHeader title="Orders" />
      <form className="mb-4 flex gap-2" role="search">
        <Input name="userId" defaultValue={userId} placeholder="Filter by user ID" aria-label="User ID" className="max-w-sm font-mono text-xs" />
        {first(sp.status) && <input type="hidden" name="status" value={first(sp.status)} />}
        <Button type="submit" variant="secondary">Filter</Button>
      </form>
      <div className="mb-4"><FilterChips basePath="/orders" params={sp} name="status" options={[{ value: "", label: "All" }, ...STATUSES.map((s) => ({ value: s, label: s.replace(/([a-z])([A-Z])/g, "$1 $2") }))]} /></div>
      <Table>
        <THead><TR><TH>Order</TH><TH>Total</TH><TH>Weight</TH><TH>Status</TH><TH>Created</TH><TH>Updated</TH></TR></THead>
        <tbody>
          {data.items.map((o) => (
            <TR key={o.id}>
              <TD><Link href={`/orders/${o.id}`} className="font-mono text-xs font-semibold text-brand-600 hover:underline">{shortId(o.id)}</Link></TD>
              <TD className="tabular">{formatMoney(toNumber(o.itemPrice) + toNumber(o.reward), o.currency)}</TD>
              <TD className="tabular">{toNumber(o.weightKg)} kg</TD>
              <TD><StatusBadge status={o.status} /></TD>
              <TD className="text-muted">{formatDateTime(o.createdAt)}</TD>
              <TD className="text-muted">{formatDateTime(o.updatedAt)}</TD>
            </TR>
          ))}
          {data.items.length === 0 && <TR><TD colSpan={6} className="py-10 text-center text-muted">No orders match.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/orders" params={sp} page={data.page} pageSize={data.pageSize} total={data.total} />
    </>
  );
}
