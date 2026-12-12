import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Calendar, ExternalLink, Pencil, Weight } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Card, CardBody, CardHeader, CardTitle, buttonClass } from "@shipforme/ui";
import type { DeliveryRequest, Match, Trip } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { OfferDialog } from "@/components/offer-dialog";
import { RouteLine, TripCard, TrustChip } from "@/components/marketplace";
import { StatusBadge } from "@/components/status-badge";
import { formatDate, formatMoney } from "@/lib/format";
import { publicGet, sGetOrNull } from "@/lib/server-api";
import { getCurrentUser } from "@/lib/session-server";

type Props = { params: Promise<{ id: string }> };

async function load(id: string) {
  if (!/^[0-9a-f-]{36}$/i.test(id)) return null;
  return publicGet<DeliveryRequest>(`requests/${id}`);
}

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const r = await load((await params).id);
  return r ? { title: r.title } : {};
}

/** Only http(s) links are rendered as links, so a hostile `javascript:` URL can never become clickable. */
function safeUrl(value?: string | null) {
  try {
    const u = new URL(value ?? "");
    return u.protocol === "https:" || u.protocol === "http:" ? u.toString() : null;
  } catch {
    return null;
  }
}

export default async function RequestPage({ params }: Props) {
  const { id } = await params;
  const [request, user, locale, t, c] = await Promise.all([load(id), getCurrentUser(), getLocale(), getTranslations("requests"), getTranslations("categories")]);
  if (!request) notFound();

  const isOwner = user?.id === request.requester.userId;
  const canCancel = isOwner && request.status === "Open";
  const itemUrl = safeUrl(request.itemUrl);

  let matches: Trip[] = [];
  if (isOwner && request.status === "Open") {
    const found = (await sGetOrNull<Match[]>(`matches/requests/${request.id}/trips`)) ?? [];
    const details = await Promise.all(found.slice(0, 4).map((m) => publicGet<Trip>(`trips/${m.tripId}`)));
    matches = details.filter((x): x is Trip => !!x);
  }

  return (
    <div className="container-page py-8">
      <div className="grid gap-6 lg:grid-cols-[1fr_22rem]">
        <div className="space-y-6">
          <Card>
            <CardBody className="space-y-5 p-6">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <h1 className="text-2xl font-bold">{request.title}</h1>
                  <div className="mt-2"><RouteLine from={request.originCountry} to={request.destinationCountry} fromCity={request.originCity} toCity={request.destinationCity} locale={locale} /></div>
                </div>
                <StatusBadge status={request.status} />
              </div>
              <dl className="grid gap-4 sm:grid-cols-3">
                <div className="rounded-xl bg-canvas p-4"><dt className="text-xs text-muted">{t("category")}</dt><dd className="mt-1 font-semibold">{c(request.category)}</dd></div>
                <div className="rounded-xl bg-canvas p-4"><dt className="flex items-center gap-1.5 text-xs text-muted"><Weight className="size-3.5" aria-hidden />{t("weight")}</dt><dd className="tabular mt-1 font-semibold">{request.weightKg} kg</dd></div>
                <div className="rounded-xl bg-canvas p-4"><dt className="flex items-center gap-1.5 text-xs text-muted"><Calendar className="size-3.5" aria-hidden />{t("neededBy")}</dt><dd className="mt-1 font-semibold">{request.neededBy ? formatDate(request.neededBy, locale) : t("flexible")}</dd></div>
              </dl>
              {request.description && (
                <div>
                  <h2 className="text-sm font-semibold">{t("description")}</h2>
                  <p className="mt-1 whitespace-pre-line text-ink-soft">{request.description}</p>
                </div>
              )}
              {itemUrl && (
                <a href={itemUrl} target="_blank" rel="noopener noreferrer nofollow" className="inline-flex items-center gap-1.5 text-sm font-semibold text-brand-600 hover:underline">
                  <ExternalLink className="size-4" aria-hidden />{t("viewItemPage")}
                </a>
              )}
            </CardBody>
          </Card>

          <Card>
            <CardHeader><CardTitle>{t("aboutRequester")}</CardTitle></CardHeader>
            <CardBody className="flex flex-wrap items-center justify-between gap-4">
              <TrustChip name={request.requester.name} verified={request.requester.kycVerified} rating={request.requester.averageRating} count={request.requester.ratingCount} />
              {user && <Link href={`/u/${request.requester.userId}`} className={buttonClass({ variant: "secondary", size: "sm" })}>{t("viewProfile")}</Link>}
            </CardBody>
          </Card>

          {matches.length > 0 && (
            <section aria-labelledby="matches">
              <h2 id="matches" className="mb-3 text-lg font-semibold">{t("suggestedTrips")}</h2>
              <div className="grid gap-4 sm:grid-cols-2">{matches.map((x) => <TripCard key={x.id} trip={x} />)}</div>
            </section>
          )}
        </div>

        <aside className="lg:sticky lg:top-24 lg:self-start">
          <Card>
            <CardBody className="space-y-4 p-6">
              <dl className="space-y-3">
                <div><dt className="text-sm text-muted">{t("reward")}</dt><dd className="tabular font-display text-3xl font-extrabold text-success-600">{formatMoney(request.offeredReward, request.currency, locale)}</dd></div>
                {request.itemPrice ? <div><dt className="text-sm text-muted">{t("itemPrice")}</dt><dd className="tabular font-semibold">{formatMoney(request.itemPrice, request.currency, locale)}</dd></div> : null}
              </dl>
              {isOwner ? (
                <div className="space-y-2">
                  <Link href={`/requests/${request.id}/edit`} className={buttonClass({ variant: "secondary", className: "w-full" })}><Pencil className="size-4" aria-hidden />{t("edit")}</Link>
                  {canCancel && <ConfirmAction label={t("cancelRequest")} title={t("cancelRequestTitle")} description={t("cancelRequestBody")} path={`requests/${request.id}/cancel`} variant="secondary" className="w-full" successMessage={t("cancelled")} />}
                </div>
              ) : request.status === "Open" ? (
                <OfferDialog mode="request" request={request} />
              ) : null}
              <p className="text-xs text-muted">{t("itemPriceNote")}</p>
            </CardBody>
          </Card>
        </aside>
      </div>
    </div>
  );
}
