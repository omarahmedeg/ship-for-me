import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Calendar, Pencil, Plane, ShieldCheck, Weight } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Card, CardBody, CardHeader, CardTitle, buttonClass } from "@shipforme/ui";
import type { DeliveryRequest, Match, Trip } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { OfferDialog } from "@/components/offer-dialog";
import { RequestCard, RouteLine, TrustChip } from "@/components/marketplace";
import { StatusBadge } from "@/components/status-badge";
import { formatDate, formatMoney } from "@/lib/format";
import { sGetOrNull, publicGet } from "@/lib/server-api";
import { getCurrentUser } from "@/lib/session-server";

type Props = { params: Promise<{ id: string }> };

async function load(id: string) {
  if (!/^[0-9a-f-]{36}$/i.test(id)) return null;
  return publicGet<Trip>(`trips/${id}`);
}

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const trip = await load((await params).id);
  if (!trip) return {};
  return { title: `${trip.originCity} → ${trip.destinationCity}` };
}

export default async function TripPage({ params }: Props) {
  const { id } = await params;
  const [trip, user, locale, t] = await Promise.all([load(id), getCurrentUser(), getLocale(), getTranslations("trips")]);
  if (!trip) notFound();

  const isOwner = user?.id === trip.traveler.userId;
  const canCancel = isOwner && (trip.status === "Active" || trip.status === "Full");

  let matches: DeliveryRequest[] = [];
  if (isOwner && trip.status === "Active") {
    const found = (await sGetOrNull<Match[]>(`matches/trips/${trip.id}/requests`)) ?? [];
    const details = await Promise.all(found.slice(0, 4).map((m) => publicGet<DeliveryRequest>(`requests/${m.requestId}`)));
    matches = details.filter((r): r is DeliveryRequest => !!r);
  }

  return (
    <div className="container-page py-8">
      <div className="grid gap-6 lg:grid-cols-[1fr_22rem]">
        <div className="space-y-6">
          <Card>
            <CardBody className="space-y-5 p-6">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <RouteLine from={trip.originCountry} to={trip.destinationCountry} fromCity={trip.originCity} toCity={trip.destinationCity} locale={locale} />
                <StatusBadge status={trip.status} />
              </div>
              <dl className="grid gap-4 sm:grid-cols-3">
                <div className="rounded-xl bg-canvas p-4">
                  <dt className="flex items-center gap-1.5 text-xs text-muted"><Calendar className="size-3.5" aria-hidden />{t("departs")}</dt>
                  <dd className="mt-1 font-semibold">{formatDate(trip.departureAt, locale, { dateStyle: "full" })}</dd>
                </div>
                <div className="rounded-xl bg-canvas p-4">
                  <dt className="flex items-center gap-1.5 text-xs text-muted"><Plane className="size-3.5" aria-hidden />{t("arrives")}</dt>
                  <dd className="mt-1 font-semibold">{trip.arrivalAt ? formatDate(trip.arrivalAt, locale, { dateStyle: "full" }) : "—"}</dd>
                </div>
                <div className="rounded-xl bg-canvas p-4">
                  <dt className="flex items-center gap-1.5 text-xs text-muted"><Weight className="size-3.5" aria-hidden />{t("space")}</dt>
                  <dd className="tabular mt-1 font-semibold">{trip.availableKg} / {trip.totalCapacityKg} kg</dd>
                </div>
              </dl>
              {trip.notes && (
                <div>
                  <h2 className="text-sm font-semibold">{t("notes")}</h2>
                  <p className="mt-1 whitespace-pre-line text-ink-soft">{trip.notes}</p>
                </div>
              )}
            </CardBody>
          </Card>

          <Card>
            <CardHeader><CardTitle>{t("aboutTraveler")}</CardTitle></CardHeader>
            <CardBody className="flex flex-wrap items-center justify-between gap-4">
              <TrustChip name={trip.traveler.name} verified={trip.traveler.kycVerified} rating={trip.traveler.averageRating} count={trip.traveler.ratingCount} />
              <dl className="flex gap-6 text-sm">
                <div><dt className="text-muted">{t("completedOrders")}</dt><dd className="tabular font-semibold">{trip.traveler.completedOrders}</dd></div>
                <div><dt className="text-muted">{t("trustScore")}</dt><dd className="tabular font-semibold">{trip.traveler.trustScore}/100</dd></div>
              </dl>
              {user && <Link href={`/u/${trip.traveler.userId}`} className={buttonClass({ variant: "secondary", size: "sm" })}>{t("viewProfile")}</Link>}
            </CardBody>
          </Card>

          {matches.length > 0 && (
            <section aria-labelledby="matches">
              <h2 id="matches" className="mb-3 text-lg font-semibold">{t("suggestedRequests")}</h2>
              <div className="grid gap-4 sm:grid-cols-2">{matches.map((r) => <RequestCard key={r.id} request={r} />)}</div>
            </section>
          )}
        </div>

        <aside className="lg:sticky lg:top-24 lg:self-start">
          <Card>
            <CardBody className="space-y-4 p-6">
              <div>
                <p className="text-sm text-muted">{t("pricePerKg")}</p>
                <p className="tabular font-display text-3xl font-extrabold">{formatMoney(trip.pricePerKg, trip.currency, locale)}</p>
              </div>
              {isOwner ? (
                <div className="space-y-2">
                  <Link href={`/trips/${trip.id}/edit`} className={buttonClass({ variant: "secondary", className: "w-full" })}><Pencil className="size-4" aria-hidden />{t("edit")}</Link>
                  {canCancel && (
                    <ConfirmAction label={t("cancelTrip")} title={t("cancelTripTitle")} description={t("cancelTripBody")} path={`trips/${trip.id}/cancel`} variant="secondary" className="w-full" successMessage={t("cancelled")} />
                  )}
                </div>
              ) : trip.status === "Active" ? (
                <OfferDialog mode="trip" trip={trip} />
              ) : null}
              <p className="flex items-start gap-2 text-xs text-muted"><ShieldCheck className="mt-0.5 size-4 shrink-0 text-success-600" aria-hidden />{t("escrowReassurance")}</p>
            </CardBody>
          </Card>
        </aside>
      </div>
    </div>
  );
}
