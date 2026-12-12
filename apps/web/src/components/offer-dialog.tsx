"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Handshake } from "lucide-react";
import { Alert, Button, Dialog, DialogContent, DialogTrigger, Field, Input, Select, Skeleton, Textarea, buttonClass } from "@shipforme/ui";
import { apiGet, apiPost, type DeliveryRequest, type Offer, type Trip } from "@shipforme/api-client";
import { QuoteBreakdown } from "./quote-breakdown";
import { useUser } from "./providers";
import { useApiError } from "@/lib/forms";
import { formatMoney, toNumber } from "@/lib/format";

type Props = { mode: "trip"; trip: Trip } | { mode: "request"; request: DeliveryRequest };

/**
 * Starts a negotiation. On a trip page the visitor is a requester and chooses one of their requests;
 * on a request page the visitor is a traveler and chooses one of their trips.
 */
export function OfferDialog(props: Props) {
  const t = useTranslations("offers");
  const locale = useLocale();
  const user = useUser();
  const router = useRouter();
  const pathname = usePathname();
  const apiError = useApiError();
  const [open, setOpen] = useState(false);
  const [selected, setSelected] = useState("");
  const [reward, setReward] = useState("");
  const [message, setMessage] = useState("");
  const [submitting, setSubmitting] = useState(false);

  const isTrip = props.mode === "trip";
  const route = isTrip ? { from: props.trip.originCountry, to: props.trip.destinationCountry, currency: props.trip.currency } : { from: props.request.originCountry, to: props.request.destinationCountry, currency: props.request.currency };

  const mine = useQuery({
    queryKey: [isTrip ? "requests" : "trips", "mine", "offer-candidates"],
    queryFn: () => apiGet<(DeliveryRequest | Trip)[]>(isTrip ? "requests/mine" : "trips/mine"),
    enabled: open && !!user,
  });

  const candidates = useMemo(
    () =>
      (mine.data ?? []).filter(
        (c) => (isTrip ? c.status === "Open" : c.status === "Active") && c.originCountry === route.from && c.destinationCountry === route.to && c.currency === route.currency,
      ),
    [mine.data, isTrip, route.from, route.to, route.currency],
  );

  const chosen = candidates.find((c) => c.id === selected);
  const request = (isTrip ? chosen : props.mode === "request" ? props.request : undefined) as DeliveryRequest | undefined;
  const trip = (isTrip ? (props as { trip: Trip }).trip : chosen) as Trip | undefined;
  const suggested = request && trip ? (isTrip ? Math.max(1, Math.round(toNumber(trip.pricePerKg) * toNumber(request.weightKg))) : toNumber(request.offeredReward)) : 0;
  const rewardNumber = Number(reward || suggested || 0);

  async function submit() {
    if (!request || !trip) return;
    setSubmitting(true);
    try {
      const offer = await apiPost<Offer>("offers", { tripId: trip.id, requestId: request.id, reward: rewardNumber, message: message.trim() || null });
      router.push(`/offers/${offer.id}`);
    } catch (e) {
      apiError(e);
      setSubmitting(false);
    }
  }

  if (!user) {
    return (
      <Link href={`/login?next=${encodeURIComponent(pathname)}`} className={buttonClass({ size: "lg", className: "w-full" })}>
        {t("loginToOffer")}
      </Link>
    );
  }

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>
        <Button size="lg" className="w-full"><Handshake className="size-4" aria-hidden />{isTrip ? t("requestSpace") : t("offerToCarry")}</Button>
      </DialogTrigger>
      <DialogContent title={isTrip ? t("requestSpace") : t("offerToCarry")} description={t("dialogHint")}>
        <div className="space-y-4">
          {mine.isLoading ? (
            <Skeleton className="h-10 w-full" />
          ) : candidates.length === 0 && isTrip ? (
            <Alert tone="warning" title={t("noMatchingRequests")}>
              <Link href="/requests/new" className="font-semibold underline">{t("createRequestFirst")}</Link>
            </Alert>
          ) : candidates.length === 0 && !isTrip ? (
            <Alert tone="warning" title={t("noMatchingTrips")}>
              <Link href="/trips/new" className="font-semibold underline">{t("createTripFirst")}</Link>
            </Alert>
          ) : (
            <>
              {isTrip && (
                <Field label={t("chooseRequest")} required>
                  {(p) => (
                    <Select {...p} value={selected} onChange={(e) => { setSelected(e.target.value); setReward(""); }}>
                      <option value="">—</option>
                      {candidates.map((c) => <option key={c.id} value={c.id}>{(c as DeliveryRequest).title} · {(c as DeliveryRequest).weightKg} kg</option>)}
                    </Select>
                  )}
                </Field>
              )}
              {!isTrip && (
                <Field label={t("chooseTrip")} required>
                  {(p) => (
                    <Select {...p} value={selected} onChange={(e) => { setSelected(e.target.value); setReward(""); }}>
                      <option value="">—</option>
                      {candidates.map((c) => <option key={c.id} value={c.id}>{(c as Trip).originCity} → {(c as Trip).destinationCity} · {(c as Trip).availableKg} kg</option>)}
                    </Select>
                  )}
                </Field>
              )}
              {request && trip && (
                <>
                  <Field label={t("reward", { currency: route.currency })} hint={t("rewardHint", { suggested: formatMoney(suggested, route.currency, locale) })} required>
                    {(p) => <Input {...p} type="number" min={1} step="0.5" inputMode="decimal" value={reward} placeholder={String(suggested)} onChange={(e) => setReward(e.target.value)} />}
                  </Field>
                  <Field label={t("message")}>
                    {(p) => <Textarea {...p} maxLength={500} value={message} onChange={(e) => setMessage(e.target.value)} placeholder={t("messagePlaceholder")} />}
                  </Field>
                  <QuoteBreakdown itemPrice={toNumber(request.itemPrice)} reward={rewardNumber} currency={route.currency} role="both" />
                  <p className="text-xs text-muted">{t("escrowNote")}</p>
                  <Button size="lg" className="w-full" loading={submitting} disabled={!rewardNumber || rewardNumber <= 0} onClick={submit}>{t("sendOffer")}</Button>
                </>
              )}
            </>
          )}
        </div>
      </DialogContent>
    </Dialog>
  );
}
