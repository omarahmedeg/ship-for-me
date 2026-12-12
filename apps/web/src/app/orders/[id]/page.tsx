import type { Metadata } from "next";
import Link from "next/link";
import { ArrowRight, Receipt } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Card, CardBody, CardHeader, CardTitle } from "@shipforme/ui";
import type { DeliveryRequest, OrderDetail, Payment, ProfileSummary, Trip } from "@shipforme/api-client";
import { OrderActions } from "@/components/order-actions";
import { OrderTracker, reachedStep } from "@/components/order-tracker";
import { ReviewPanel } from "@/components/review-panel";
import { SecureFile } from "@/components/secure-image";
import { StatusBadge } from "@/components/status-badge";
import { formatDateTime, formatMoney, toNumber } from "@/lib/format";
import { publicGet, sGet, sGetOrNull } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("orders"))("detailTitle"), robots: { index: false } };
}

export default async function OrderPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const [detail, payment, locale, t, tl] = await Promise.all([
    sGet<OrderDetail>(`orders/${id}`),
    sGetOrNull<Payment>(`payments/orders/${id}`),
    getLocale(),
    getTranslations("orders"),
    getTranslations("orders.timeline"),
  ]);
  const { order, timeline } = detail;
  const isTraveler = order.yourRole === "traveler";
  const peerId = isTraveler ? order.requesterId : order.travelerId;
  const [request, trip, peer] = await Promise.all([
    publicGet<DeliveryRequest>(`requests/${order.requestId}`),
    publicGet<Trip>(`trips/${order.tripId}`),
    sGetOrNull<ProfileSummary>(`profiles/${peerId}`),
  ]);

  const total = toNumber(payment?.total ?? toNumber(order.itemPrice) + toNumber(order.reward));
  const row = (label: string, value: number, strong = false) => (
    <div className={`flex items-center justify-between ${strong ? "border-t border-line pt-2 font-semibold" : ""}`}>
      <dt className={strong ? "" : "text-muted"}>{label}</dt>
      <dd className="tabular">{formatMoney(value, order.currency, locale)}</dd>
    </div>
  );

  return (
    <div className="container-page py-8">
      <div className="grid gap-6 lg:grid-cols-[1fr_24rem]">
        <div className="space-y-6">
          <Card>
            <CardBody className="space-y-6 p-6">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <p className="text-sm text-muted">{isTraveler ? t("youAreTraveler") : t("youAreRequester")} · {peer ? t("with", { name: peer.fullName }) : ""}</p>
                  <h1 className="mt-1 text-2xl font-bold">{request?.title ?? t("order")}</h1>
                  {trip && (
                    <Link href={`/trips/${trip.id}`} className="mt-2 inline-flex items-center gap-2 font-display font-bold hover:text-brand-600">
                      {trip.originCity}<ArrowRight className="size-4 text-accent-500 rtl:rotate-180" aria-hidden />{trip.destinationCity}
                    </Link>
                  )}
                </div>
                <StatusBadge status={order.status} />
              </div>
              <OrderTracker status={order.status} reached={reachedStep(timeline)} />
            </CardBody>
          </Card>

          {order.status === "Completed" && <ReviewPanel orderId={order.id} />}

          {order.purchaseReceiptFileId && (
            <Card>
              <CardHeader><CardTitle className="flex items-center gap-2"><Receipt className="size-4" aria-hidden />{t("receipt")}</CardTitle></CardHeader>
              <CardBody><SecureFile fileId={order.purchaseReceiptFileId} alt={t("receipt")} className="h-40 w-40" /></CardBody>
            </Card>
          )}

          <Card>
            <CardHeader><CardTitle>{t("activity")}</CardTitle></CardHeader>
            <CardBody>
              <ol className="relative space-y-4 border-s border-line ps-6">
                {[...timeline].reverse().map((e, i) => (
                  <li key={`${e.type}-${e.at}-${i}`} className="relative">
                    <span className="absolute -start-[1.9rem] top-1.5 size-3 rounded-full border-2 border-surface bg-brand-600" aria-hidden />
                    <p className="text-sm font-semibold">{tl.has(e.type) ? tl(e.type) : e.type}</p>
                    {e.note && e.type !== "completed" && <p className="text-sm text-ink-soft">{e.note}</p>}
                    <p className="text-xs text-muted">{formatDateTime(e.at, locale)}</p>
                  </li>
                ))}
              </ol>
            </CardBody>
          </Card>
        </div>

        <aside className="space-y-4 lg:sticky lg:top-24 lg:self-start">
          <Card>
            <CardBody className="space-y-4 p-6">
              <OrderActions order={order} total={total} />
            </CardBody>
          </Card>
          <Card>
            <CardHeader><CardTitle>{t("payment")}</CardTitle></CardHeader>
            <CardBody>
              <dl className="space-y-1.5 text-sm">
                {isTraveler ? (
                  payment ? (
                    <>
                      {row(t("itemPriceReimbursed"), toNumber(payment.itemPrice))}
                      {row(t("reward"), toNumber(payment.reward))}
                      {row(t("commission"), -toNumber(payment.travelerCommission))}
                      {row(t("youReceive"), toNumber(payment.travelerReceives), true)}
                    </>
                  ) : null
                ) : (
                  <>
                    {row(t("itemPrice"), toNumber(order.itemPrice))}
                    {row(t("reward"), toNumber(order.reward))}
                    {payment && row(t("serviceFee"), toNumber(payment.serviceFee))}
                    {row(t("total"), total, true)}
                  </>
                )}
              </dl>
              {payment && <p className="mt-3 text-xs text-muted">{t(`paymentStatus.${payment.status}`)}</p>}
            </CardBody>
          </Card>
        </aside>
      </div>
    </div>
  );
}
