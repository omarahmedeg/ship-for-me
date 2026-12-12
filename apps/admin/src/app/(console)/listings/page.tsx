import type { Metadata } from "next";
import { PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { DeliveryRequest, Paged, Trip } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { FilterChips, Pager } from "@/components/pager";
import { StatusBadge } from "@/components/status-badge";
import { first, formatDate, formatMoney, pageOf, shortId, toNumber } from "@/lib/format";
import { sGet } from "@/lib/server-api";

export const metadata: Metadata = { title: "Trips & requests" };

export default async function ListingsPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const tab = first(sp.tab) === "requests" ? "requests" : "trips";
  const params = { ...sp, tab };
  const status = first(sp.status);
  const page = pageOf(sp.page);

  return (
    <>
      <PageHeader title="Trips & requests" description="Cancel listings that break the rules. Open orders are not affected." />
      <div className="mb-3"><FilterChips basePath="/listings" params={{ tab }} name="tab" options={[{ value: "trips", label: "Trips" }, { value: "requests", label: "Requests" }]} /></div>
      <div className="mb-4"><FilterChips basePath="/listings" params={params} name="status" options={[{ value: "", label: "All" }, ...(tab === "trips" ? ["Active", "Full", "Cancelled", "Completed", "Expired"] : ["Open", "Matched", "Completed", "Cancelled", "Expired"]).map((s) => ({ value: s, label: s }))]} /></div>
      {tab === "trips" ? <Trips status={status} page={page} params={params} /> : <Requests status={status} page={page} params={params} />}
    </>
  );
}

async function Trips({ status, page, params }: { status?: string; page: number; params: Record<string, string | string[] | undefined> }) {
  const data = await sGet<Paged<Trip>>("admin/trips", { status, page, pageSize: 25 });
  return (
    <>
      <Table>
        <THead><TR><TH>Route</TH><TH>Departs</TH><TH>Space</TH><TH>Price / kg</TH><TH>Traveler</TH><TH>Status</TH><TH /></TR></THead>
        <tbody>
          {data.items.map((t) => (
            <TR key={t.id}>
              <TD className="font-semibold">{t.originCity} → {t.destinationCity}<div className="font-mono text-[11px] font-normal text-muted">{shortId(t.id)}</div></TD>
              <TD>{formatDate(t.departureAt)}</TD>
              <TD className="tabular">{toNumber(t.availableKg)} / {toNumber(t.totalCapacityKg)} kg</TD>
              <TD className="tabular">{formatMoney(t.pricePerKg, t.currency)}</TD>
              <TD>{t.traveler.name}</TD>
              <TD><StatusBadge status={t.status} /></TD>
              <TD>{["Active", "Full"].includes(t.status) && <ConfirmAction label="Cancel" title="Cancel this trip?" description="The trip disappears from search and the traveler is told why." path={`admin/trips/${t.id}/cancel`} reasonField="reason" successMessage="Trip cancelled" />}</TD>
            </TR>
          ))}
          {data.items.length === 0 && <TR><TD colSpan={7} className="py-10 text-center text-muted">No trips.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/listings" params={params} page={data.page} pageSize={data.pageSize} total={data.total} />
    </>
  );
}

async function Requests({ status, page, params }: { status?: string; page: number; params: Record<string, string | string[] | undefined> }) {
  const data = await sGet<Paged<DeliveryRequest>>("admin/requests", { status, page, pageSize: 25 });
  return (
    <>
      <Table>
        <THead><TR><TH>Item</TH><TH>Route</TH><TH>Item price</TH><TH>Reward</TH><TH>Requester</TH><TH>Status</TH><TH /></TR></THead>
        <tbody>
          {data.items.map((r) => (
            <TR key={r.id}>
              <TD className="max-w-xs font-semibold"><span className="line-clamp-2">{r.title}</span><div className="font-mono text-[11px] font-normal text-muted">{shortId(r.id)}</div>{r.itemUrl && <a href={r.itemUrl} rel="noopener noreferrer nofollow" target="_blank" className="text-xs font-normal text-brand-600 hover:underline">Item link</a>}</TD>
              <TD>{r.originCity} → {r.destinationCity}</TD>
              <TD className="tabular">{formatMoney(r.itemPrice, r.currency)}</TD>
              <TD className="tabular">{formatMoney(r.offeredReward, r.currency)}</TD>
              <TD>{r.requester.name}</TD>
              <TD><StatusBadge status={r.status} /></TD>
              <TD>{["Open", "Matched"].includes(r.status) && <ConfirmAction label="Cancel" title="Cancel this request?" description="Removes it from search and notifies the requester." path={`admin/requests/${r.id}/cancel`} reasonField="reason" successMessage="Request cancelled" />}</TD>
            </TR>
          ))}
          {data.items.length === 0 && <TR><TD colSpan={7} className="py-10 text-center text-muted">No requests.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/listings" params={params} page={data.page} pageSize={data.pageSize} total={data.total} />
    </>
  );
}
