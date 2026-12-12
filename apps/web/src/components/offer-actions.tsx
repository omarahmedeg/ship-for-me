"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { Check, Loader2, MessageSquareReply, X } from "lucide-react";
import { Alert, Button, Dialog, DialogClose, DialogContent, DialogTrigger, Field, Input, Textarea, buttonClass, toast } from "@shipforme/ui";
import { apiGet, apiPost, type Offer, type Order, type Paged } from "@shipforme/api-client";
import { ConfirmAction } from "./confirm-action";
import { QuoteBreakdown } from "./quote-breakdown";
import { useApiError } from "@/lib/forms";

export function OfferActions({ offer, itemPrice }: { offer: Offer; itemPrice: number }) {
  const t = useTranslations("offers");
  const router = useRouter();
  const apiError = useApiError();
  const [open, setOpen] = useState(false);
  const [reward, setReward] = useState(String(offer.reward));
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);

  if (offer.status === "Accepted") return <OrderLink offerId={offer.id} />;
  if (offer.status !== "Pending") return <Alert tone="info">{t("closedNotice")}</Alert>;

  async function counter() {
    setBusy(true);
    try {
      await apiPost(`offers/${offer.id}/counter`, { reward: Number(reward), message: message.trim() || null });
      toast.success(t("counterSent"));
      setOpen(false);
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  if (!offer.yourTurn) {
    return (
      <div className="space-y-3">
        <Alert tone="info">{t("waitingForOther")}</Alert>
        <ConfirmAction label={t("withdraw")} title={t("withdrawTitle")} description={t("withdrawBody")} path={`offers/${offer.id}/withdraw`} variant="secondary" className="w-full" successMessage={t("withdrawn")} />
      </div>
    );
  }

  return (
    <div className="space-y-3">
      <ConfirmAction
        label={t("accept")}
        title={t("acceptTitle")}
        description={t("acceptBody")}
        path={`offers/${offer.id}/accept`}
        variant="primary"
        size="lg"
        className="w-full"
        icon={<Check className="size-4" aria-hidden />}
        successMessage={t("accepted")}
      />
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogTrigger asChild>
          <Button variant="secondary" className="w-full"><MessageSquareReply className="size-4" aria-hidden />{t("counter")}</Button>
        </DialogTrigger>
        <DialogContent title={t("counterTitle")} description={t("counterBody")}>
          <div className="space-y-4">
            <Field label={t("reward", { currency: offer.currency })} required>
              {(p) => <Input {...p} type="number" min={1} step="0.5" inputMode="decimal" value={reward} onChange={(e) => setReward(e.target.value)} />}
            </Field>
            <Field label={t("message")}>{(p) => <Textarea {...p} maxLength={500} value={message} onChange={(e) => setMessage(e.target.value)} />}</Field>
            <QuoteBreakdown itemPrice={itemPrice} reward={Number(reward) || 0} currency={offer.currency} role="both" />
            <div className="flex justify-end gap-2">
              <DialogClose asChild><Button variant="secondary">{t("cancel")}</Button></DialogClose>
              <Button loading={busy} disabled={!Number(reward) || Number(reward) <= 0} onClick={counter}>{t("sendCounter")}</Button>
            </div>
          </div>
        </DialogContent>
      </Dialog>
      <ConfirmAction label={t("reject")} title={t("rejectTitle")} description={t("rejectBody")} path={`offers/${offer.id}/reject`} variant="ghost" className="w-full text-danger-600" icon={<X className="size-4" aria-hidden />} successMessage={t("rejected")} />
    </div>
  );
}

/** Orders are created asynchronously after an accept, so poll briefly until the order for this offer appears. */
function OrderLink({ offerId }: { offerId: string }) {
  const t = useTranslations("offers");
  const router = useRouter();
  const [giveUp, setGiveUp] = useState(false);
  const { data } = useQuery({
    queryKey: ["order-for-offer", offerId],
    queryFn: async () => (await apiGet<Paged<Order>>("orders/mine", { pageSize: 20 })).items.find((o) => o.offerId === offerId) ?? null,
    refetchInterval: (q) => (q.state.data || giveUp ? false : 1500),
  });

  useEffect(() => {
    const timer = setTimeout(() => setGiveUp(true), 30_000);
    return () => clearTimeout(timer);
  }, []);

  useEffect(() => {
    if (data) router.prefetch(`/orders/${data.id}`);
  }, [data, router]);

  if (data) {
    return (
      <div className="space-y-3">
        <Alert tone="success" title={t("orderCreatedTitle")}>{t("orderCreatedBody")}</Alert>
        <Link href={`/orders/${data.id}`} className={buttonClass({ size: "lg", className: "w-full" })}>{t("goToOrder")}</Link>
      </div>
    );
  }
  if (giveUp) {
    return (
      <div className="space-y-3">
        <Alert tone="warning">{t("orderSlow")}</Alert>
        <Link href="/orders" className={buttonClass({ variant: "secondary", className: "w-full" })}>{t("goToOrders")}</Link>
      </div>
    );
  }
  return (
    <Alert tone="info">
      <span className="inline-flex items-center gap-2"><Loader2 className="size-4 animate-spin" aria-hidden />{t("preparingOrder")}</span>
    </Alert>
  );
}
