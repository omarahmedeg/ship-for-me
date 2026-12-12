import { useTranslations } from "next-intl";
import { Badge } from "@shipforme/ui";

type Tone = "neutral" | "brand" | "success" | "warning" | "danger" | "accent";

const TONES: Record<string, Tone> = {
  // orders
  AwaitingPayment: "warning", Funded: "brand", ItemPurchased: "brand", InTransit: "accent", Delivered: "accent",
  Completed: "success", Cancelled: "neutral", Disputed: "danger", Refunded: "neutral", OnHold: "warning",
  // offers
  Pending: "warning", Accepted: "success", Rejected: "danger", Withdrawn: "neutral", Expired: "neutral", Superseded: "neutral",
  // trips and requests
  Active: "success", Full: "warning", Open: "success", Matched: "brand",
  // payouts
  ReviewRequired: "warning", Requested: "warning", Approved: "success", Paid: "success",
  // disputes
  UnderReview: "brand", Resolved: "success",
  // identity verification
  None: "neutral", Required: "warning",
};

/** Plain-text status, for filter chips and sentences. */
export function StatusLabel({ status }: { status: string }) {
  const t = useTranslations("status");
  return <>{t.has(status) ? t(status) : status}</>;
}

/** One badge for every status vocabulary in the product; wording comes from the `status` message namespace. */
export function StatusBadge({ status, className }: { status: string; className?: string }) {
  const t = useTranslations("status");
  return (
    <Badge tone={TONES[status] ?? "neutral"} className={className}>
      {t.has(status) ? t(status) : status}
    </Badge>
  );
}
