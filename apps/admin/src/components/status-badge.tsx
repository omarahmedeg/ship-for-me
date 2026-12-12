import { Badge } from "@shipforme/ui";

type Tone = "neutral" | "brand" | "success" | "warning" | "danger" | "accent";

const TONES: Record<string, Tone> = {
  AwaitingPayment: "warning", Funded: "brand", ItemPurchased: "brand", InTransit: "accent", Delivered: "accent",
  Completed: "success", Cancelled: "neutral", Disputed: "danger", Refunded: "neutral", OnHold: "warning",
  Pending: "warning", Accepted: "success", Rejected: "danger", Withdrawn: "neutral", Expired: "neutral", Superseded: "neutral",
  Active: "success", Full: "warning", Open: "success", Matched: "brand",
  ReviewRequired: "warning", Requested: "warning", Approved: "success", Paid: "success",
  UnderReview: "brand", Resolved: "success",
  None: "neutral", Required: "warning",
  // fraud
  Confirmed: "danger", Dismissed: "neutral", Reviewed: "success",
  low: "neutral", medium: "warning", high: "danger", critical: "danger",
  Low: "neutral", Medium: "warning", High: "danger", Critical: "danger",
  // health
  Healthy: "success", Degraded: "warning", Unhealthy: "danger", Up: "success", Down: "danger",
};

const humanize = (s: string) => s.replace(/([a-z])([A-Z])/g, "$1 $2").replace(/_/g, " ");

export function StatusBadge({ status, className }: { status: string; className?: string }) {
  return <Badge tone={TONES[status] ?? "neutral"} className={className}>{humanize(status)}</Badge>;
}
