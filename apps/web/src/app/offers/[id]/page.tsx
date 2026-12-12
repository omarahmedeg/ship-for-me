import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { ArrowRight } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Card, CardBody, CardHeader, CardTitle } from "@shipforme/ui";
import type { Offer, OfferRevision, ProfileSummary } from "@shipforme/api-client";
import { OfferActions } from "@/components/offer-actions";
import { QuoteBreakdown } from "@/components/quote-breakdown";
import { StatusBadge } from "@/components/status-badge";
import { formatDateTime, formatMoney, toNumber } from "@/lib/format";
import { sGet, sGetOrNull } from "@/lib/server-api";
import { getCurrentUser } from "@/lib/session-server";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("offers"))("detailTitle"), robots: { index: false } };
}

export default async function OfferPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const [offerRaw, history, user, locale, t] = await Promise.all([
    sGet<Offer>(`offers/${id}`),
    sGet<OfferRevision[]>(`offers/${id}/history`),
    getCurrentUser(),
    getLocale(),
    getTranslations("offers"),
  ]);
  const offer = offerRaw;
  const request = offer.request;
  const trip = offer.trip;
  if (!request || !trip) notFound();
  const iAmTraveler = user?.id === offer.travelerId;
  const peerId = iAmTraveler ? offer.requesterId : offer.travelerId;
  const peer = await sGetOrNull<ProfileSummary>(`profiles/${peerId}`);
  const itemPrice = toNumber(request.itemPrice);

  return (
    <div className="container-page py-8">
      <div className="grid gap-6 lg:grid-cols-[1fr_22rem]">
        <div className="space-y-6">
          <Card>
            <CardBody className="space-y-4 p-6">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <p className="text-sm text-muted">{iAmTraveler ? t("youAreTraveler") : t("youAreRequester")}</p>
                  <h1 className="mt-1 text-2xl font-bold">{request.title}</h1>
                </div>
                <StatusBadge status={offer.status} />
              </div>
              <Link href={`/trips/${trip.tripId}`} className="flex items-center gap-2 font-display text-lg font-bold hover:text-brand-600">
                {trip.originCity}<ArrowRight className="size-4 text-accent-500 rtl:rotate-180" aria-hidden />{trip.destinationCity}
              </Link>
              <dl className="grid gap-4 text-sm sm:grid-cols-3">
                <div><dt className="text-muted">{t("departs")}</dt><dd className="font-semibold">{formatDateTime(trip.departureAt, locale)}</dd></div>
                <div><dt className="text-muted">{t("weight")}</dt><dd className="tabular font-semibold">{request.weightKg} kg</dd></div>
                <div><dt className="text-muted">{iAmTraveler ? t("requester") : t("traveler")}</dt><dd className="font-semibold">{peer?.fullName ?? "—"}</dd></div>
              </dl>
              <div className="flex gap-4 text-sm">
                <Link href={`/requests/${request.requestId}`} className="text-brand-600 hover:underline">{t("viewRequest")}</Link>
                <Link href={`/trips/${trip.tripId}`} className="text-brand-600 hover:underline">{t("viewTrip")}</Link>
              </div>
            </CardBody>
          </Card>

          <Card>
            <CardHeader><CardTitle>{t("history")}</CardTitle></CardHeader>
            <CardBody>
              <ol className="relative space-y-5 border-s border-line ps-6">
                {history.map((r) => (
                  <li key={r.number} className="relative">
                    <span className="absolute -start-[1.9rem] top-1 size-3 rounded-full border-2 border-surface bg-brand-600" aria-hidden />
                    <div className="flex flex-wrap items-baseline justify-between gap-2">
                      <p className="text-sm font-semibold">{r.proposedBy === user?.id ? t("youProposed") : t("theyProposed")}</p>
                      <p className="tabular font-bold">{formatMoney(r.reward, offer.currency, locale)}</p>
                    </div>
                    {r.message && <p className="mt-1 whitespace-pre-line rounded-xl bg-canvas p-3 text-sm text-ink-soft">{r.message}</p>}
                    <p className="mt-1 text-xs text-muted">{formatDateTime(r.at, locale)}</p>
                  </li>
                ))}
              </ol>
            </CardBody>
          </Card>
        </div>

        <aside className="space-y-4 lg:sticky lg:top-24 lg:self-start">
          <Card>
            <CardBody className="space-y-4 p-6">
              <div>
                <p className="text-sm text-muted">{t("currentReward")}</p>
                <p className="tabular font-display text-3xl font-extrabold">{formatMoney(offer.reward, offer.currency, locale)}</p>
              </div>
              <QuoteBreakdown itemPrice={itemPrice} reward={toNumber(offer.reward)} currency={offer.currency} role={iAmTraveler ? "traveler" : "requester"} />
              <OfferActions offer={offer} itemPrice={itemPrice} />
              <p className="text-xs text-muted">{t("expiresAt", { date: formatDateTime(offer.expiresAt, locale) })}</p>
            </CardBody>
          </Card>
        </aside>
      </div>
    </div>
  );
}
