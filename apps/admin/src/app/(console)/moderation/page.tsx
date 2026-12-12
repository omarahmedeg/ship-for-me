import type { Metadata } from "next";
import Link from "next/link";
import { Badge, PageHeader, StarRating, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { FlaggedMessage, Paged, Review } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { FilterChips, Pager } from "@/components/pager";
import { first, formatDateTime, pageOf, shortId, toNumber } from "@/lib/format";
import { sGet } from "@/lib/server-api";

export const metadata: Metadata = { title: "Moderation" };

type AdminReview = Review & { hidden?: boolean; reviewerId?: string; revieweeId?: string };

export default async function ModerationPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const tab = first(sp.tab) === "reviews" ? "reviews" : "chat";
  const params = { ...sp, tab };

  return (
    <>
      <PageHeader title="Moderation" description="Chat messages flagged by the safety rules, and member reviews." />
      <div className="mb-4"><FilterChips basePath="/moderation" params={{ tab }} name="tab" options={[{ value: "chat", label: "Flagged chat" }, { value: "reviews", label: "Reviews" }]} /></div>
      {tab === "chat" ? <Chat sp={params} /> : <Reviews sp={params} />}
    </>
  );
}

async function Chat({ sp }: { sp: Record<string, string | string[] | undefined> }) {
  const reviewed = first(sp.reviewed) ?? "false";
  const data = await sGet<Paged<FlaggedMessage>>("admin/chat/flagged", { reviewed: reviewed === "all" ? undefined : reviewed === "true", page: pageOf(sp.page), pageSize: 25 });
  return (
    <>
      <div className="mb-4"><FilterChips basePath="/moderation" params={sp} name="reviewed" options={[{ value: "false", label: "To review" }, { value: "true", label: "Reviewed" }, { value: "all", label: "All" }]} /></div>
      <Table>
        <THead><TR><TH>Message</TH><TH>Why flagged</TH><TH>Sender</TH><TH>When</TH><TH /></TR></THead>
        <tbody>
          {data.items.map((m) => (
            <TR key={m.id}>
              <TD className="max-w-md whitespace-pre-line">{m.body}</TD>
              <TD><Badge tone="warning">{(m.reason ?? "flagged").replace(/_/g, " ")}</Badge></TD>
              <TD>{m.senderId ? <Link href={`/users/${m.senderId}`} className="font-mono text-xs text-brand-600 hover:underline">{shortId(m.senderId)}</Link> : "—"}</TD>
              <TD className="text-muted">{formatDateTime(m.at)}</TD>
              <TD>{!m.reviewed && m.id && <ConfirmAction label="Mark reviewed" variant="secondary" title="Mark as reviewed?" description="Removes it from the queue. Block the sender from their profile if needed." path={`admin/chat/flagged/${m.id}/reviewed`} successMessage="Marked reviewed" />}</TD>
            </TR>
          ))}
          {data.items.length === 0 && <TR><TD colSpan={5} className="py-10 text-center text-muted">Nothing flagged.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/moderation" params={sp} page={data.page} pageSize={data.pageSize} total={data.total} />
    </>
  );
}

async function Reviews({ sp }: { sp: Record<string, string | string[] | undefined> }) {
  const hidden = first(sp.hidden);
  const data = await sGet<Paged<AdminReview>>("admin/reviews", { hidden: hidden === undefined || hidden === "" ? undefined : hidden === "true", page: pageOf(sp.page), pageSize: 25 });
  return (
    <>
      <div className="mb-4"><FilterChips basePath="/moderation" params={sp} name="hidden" options={[{ value: "", label: "All" }, { value: "false", label: "Visible" }, { value: "true", label: "Hidden" }]} /></div>
      <Table>
        <THead><TR><TH>Rating</TH><TH>Comment</TH><TH>By</TH><TH>When</TH><TH /></TR></THead>
        <tbody>
          {data.items.map((r) => (
            <TR key={r.id}>
              <TD><StarRating value={toNumber(r.rating)} /></TD>
              <TD className="max-w-md whitespace-pre-line">{r.comment ?? <span className="text-muted">No comment</span>}{r.hidden && <Badge tone="neutral" className="ms-2">Hidden</Badge>}</TD>
              <TD>{r.reviewerName}<div className="text-xs text-muted">as {r.revieweeRole === "traveler" ? "traveler" : "requester"} reviewed</div></TD>
              <TD className="text-muted">{formatDateTime(r.createdAt)}</TD>
              <TD>{r.hidden
                ? <ConfirmAction label="Unhide" variant="secondary" title="Show this review again?" path={`admin/reviews/${r.id}/unhide`} successMessage="Review visible" />
                : <ConfirmAction label="Hide" title="Hide this review?" description="Hidden reviews no longer count towards the member's rating. Use for abuse, personal data or off-topic content." path={`admin/reviews/${r.id}/hide`} successMessage="Review hidden" />}</TD>
            </TR>
          ))}
          {data.items.length === 0 && <TR><TD colSpan={5} className="py-10 text-center text-muted">No reviews.</TD></TR>}
        </tbody>
      </Table>
      <Pager basePath="/moderation" params={sp} page={data.page} pageSize={data.pageSize} total={data.total} />
    </>
  );
}
