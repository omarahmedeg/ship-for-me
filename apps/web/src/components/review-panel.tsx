"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Lock } from "lucide-react";
import { Button, Card, CardBody, CardHeader, CardTitle, Field, Skeleton, StarRating, Textarea, toast } from "@shipforme/ui";
import { apiGet, apiPost, type OrderReviews } from "@shipforme/api-client";
import { useApiError } from "@/lib/forms";
import { formatDate, toNumber } from "@/lib/format";

/**
 * Reviews are double-blind: you can't see theirs until you've written yours (or the window closes),
 * which stops retaliation and keeps ratings honest.
 */
export function ReviewPanel({ orderId }: { orderId: string }) {
  const t = useTranslations("reviews");
  const locale = useLocale();
  const router = useRouter();
  const apiError = useApiError();
  const { data, isLoading, refetch } = useQuery({ queryKey: ["order-reviews", orderId], queryFn: () => apiGet<OrderReviews>(`reviews/orders/${orderId}`) });
  const [rating, setRating] = useState(0);
  const [comment, setComment] = useState("");
  const [busy, setBusy] = useState(false);

  if (isLoading) return <Skeleton className="h-40 w-full" />;
  if (!data) return null;

  async function submit() {
    setBusy(true);
    try {
      await apiPost("reviews", { orderId, rating, comment: comment.trim() || null });
      toast.success(t("thanks"));
      await refetch();
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  const show = (r: NonNullable<OrderReviews["mine"]>, title: string) => (
    <div className="rounded-xl bg-canvas p-4">
      <p className="text-xs font-semibold uppercase tracking-wide text-muted">{title}</p>
      <div className="mt-1 flex items-center gap-2"><StarRating value={toNumber(r.rating)} /><span className="text-xs text-muted">{formatDate(r.createdAt, locale)}</span></div>
      {r.comment && <p className="mt-2 whitespace-pre-line text-sm">{r.comment}</p>}
    </div>
  );

  return (
    <Card>
      <CardHeader><CardTitle>{t("title")}</CardTitle></CardHeader>
      <CardBody className="space-y-4">
        {data.mine && show(data.mine, t("yourReview"))}
        {data.theirs ? show(data.theirs, t("theirReview")) : data.mine && !data.theirsRevealed ? (
          <p className="flex items-center gap-2 text-sm text-muted"><Lock className="size-4" aria-hidden />{t("theirsHidden")}</p>
        ) : null}
        {data.canReview && !data.mine && (
          <div className="space-y-3">
            <p className="text-sm text-muted">{t("doubleBlind")}</p>
            <StarRating value={rating} onChange={setRating} size={28} label={t("rate")} />
            <Field label={t("comment")} hint={t("commentHint")}>{(p) => <Textarea {...p} maxLength={1000} value={comment} onChange={(e) => setComment(e.target.value)} />}</Field>
            <Button loading={busy} disabled={rating < 1} onClick={submit}>{t("submit")}</Button>
          </div>
        )}
      </CardBody>
    </Card>
  );
}
