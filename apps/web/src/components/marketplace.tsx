import Link from "next/link";
import { ArrowRight, BadgeCheck, Calendar, Package, Star, Weight } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Avatar, Badge, Card } from "@shipforme/ui";
import type { DeliveryRequest, Trip } from "@shipforme/api-client";
import { countryName, formatDate, formatMoney } from "@/lib/format";

export function RouteLine({ from, to, fromCity, toCity, locale }: { from: string; to: string; fromCity: string; toCity: string; locale: string }) {
  return (
    <div className="flex items-center gap-2 font-display text-lg font-bold">
      <span>{fromCity}</span>
      <ArrowRight className="size-4 text-accent-500 rtl:rotate-180" aria-hidden />
      <span>{toCity}</span>
      <span className="ms-1 text-xs font-medium text-muted">
        {countryName(from, locale)} → {countryName(to, locale)}
      </span>
    </div>
  );
}

export async function TrustChip({ name, verified, rating, count }: { name: string; verified: boolean; rating: number; count: number }) {
  const tc = await getTranslations("common");
  return (
    <div className="flex items-center gap-2.5">
      <Avatar name={name} size={32} />
      <div className="min-w-0 leading-tight">
        <p className="flex items-center gap-1 truncate text-sm font-semibold">
          {name}
          {verified && <BadgeCheck className="size-4 shrink-0 text-brand-600" aria-label={tc("verified")} />}
        </p>
        <p className="flex items-center gap-1 text-xs text-muted">
          <Star className="size-3 fill-amber-400 text-amber-400" aria-hidden />
          {count > 0 ? `${rating.toFixed(1)} (${count})` : tc("newMember")}
        </p>
      </div>
    </div>
  );
}

export async function TripCard({ trip }: { trip: Trip }) {
  const [locale, t] = await Promise.all([getLocale(), getTranslations("trips")]);
  return (
    <Link href={`/trips/${trip.id}`} className="block rounded-card focus-visible:outline-offset-4">
      <Card className="p-5 transition hover:-translate-y-0.5 hover:border-brand-200">
        <RouteLine from={trip.originCountry} to={trip.destinationCountry} fromCity={trip.originCity} toCity={trip.destinationCity} locale={locale} />
        <dl className="mt-4 grid grid-cols-3 gap-3 text-sm">
          <div>
            <dt className="flex items-center gap-1 text-xs text-muted"><Calendar className="size-3" aria-hidden />{t("departs")}</dt>
            <dd className="mt-0.5 font-semibold">{formatDate(trip.departureAt, locale)}</dd>
          </div>
          <div>
            <dt className="flex items-center gap-1 text-xs text-muted"><Weight className="size-3" aria-hidden />{t("space")}</dt>
            <dd className="tabular mt-0.5 font-semibold">{trip.availableKg} kg</dd>
          </div>
          <div>
            <dt className="text-xs text-muted">{t("pricePerKg")}</dt>
            <dd className="tabular mt-0.5 font-semibold">{formatMoney(trip.pricePerKg, trip.currency, locale)}</dd>
          </div>
        </dl>
        <div className="mt-4 border-t border-line pt-4">
          <TrustChip name={trip.traveler.name} verified={trip.traveler.kycVerified} rating={trip.traveler.averageRating} count={trip.traveler.ratingCount} />
        </div>
      </Card>
    </Link>
  );
}

export async function RequestCard({ request }: { request: DeliveryRequest }) {
  const [locale, tq, c] = await Promise.all([getLocale(), getTranslations("requests"), getTranslations("categories")]);
  return (
    <Link href={`/requests/${request.id}`} className="block rounded-card focus-visible:outline-offset-4">
      <Card className="p-5 transition hover:-translate-y-0.5 hover:border-brand-200">
        <div className="flex items-start justify-between gap-3">
          <h3 className="line-clamp-2 text-base font-semibold">{request.title}</h3>
          <Badge tone="brand" className="shrink-0"><Package className="size-3" aria-hidden />{c(request.category)}</Badge>
        </div>
        <div className="mt-2">
          <RouteLine from={request.originCountry} to={request.destinationCountry} fromCity={request.originCity} toCity={request.destinationCity} locale={locale} />
        </div>
        <dl className="mt-4 grid grid-cols-3 gap-3 text-sm">
          <div>
            <dt className="text-xs text-muted">{tq("reward")}</dt>
            <dd className="tabular mt-0.5 font-bold text-success-600">{formatMoney(request.offeredReward, request.currency, locale)}</dd>
          </div>
          <div>
            <dt className="text-xs text-muted">{tq("weight")}</dt>
            <dd className="tabular mt-0.5 font-semibold">{request.weightKg} kg</dd>
          </div>
          <div>
            <dt className="text-xs text-muted">{tq("neededBy")}</dt>
            <dd className="mt-0.5 font-semibold">{request.neededBy ? formatDate(request.neededBy, locale) : tq("flexible")}</dd>
          </div>
        </dl>
        <div className="mt-4 border-t border-line pt-4">
          <TrustChip name={request.requester.name} verified={request.requester.kycVerified} rating={request.requester.averageRating} count={request.requester.ratingCount} />
        </div>
      </Card>
    </Link>
  );
}
