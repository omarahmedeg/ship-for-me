import type { Metadata } from "next";
import Link from "next/link";
import { ArrowRight, Handshake, Package, Plane, Plus, ShoppingBag, Wallet as WalletIcon } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Badge, Card, CardBody, CardHeader, CardTitle, buttonClass } from "@shipforme/ui";
import type { DeliveryRequest, Offer, Order, Paged, Trip, Wallet } from "@shipforme/api-client";
import { KycNudge } from "@/components/kyc-nudge";
import { StatusBadge } from "@/components/status-badge";
import { formatDate, formatMoney, toNumber } from "@/lib/format";
import { publicGet, sGet } from "@/lib/server-api";
import { getCurrentUser } from "@/lib/session-server";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("dashboard"))("title"), robots: { index: false } };
}

const ACTIVE = new Set(["AwaitingPayment", "Funded", "ItemPurchased", "InTransit", "Delivered", "Disputed", "OnHold"]);

export default async function DashboardPage() {
  const [user, t, locale, orders, offers, trips, requests, wallet] = await Promise.all([
    getCurrentUser(),
    getTranslations("dashboard"),
    getLocale(),
    sGet<Paged<Order>>("orders/mine", { pageSize: 30 }),
    sGet<Paged<Offer>>("offers/mine", { status: "Pending", pageSize: 30 }),
    sGet<Trip[]>("trips/mine"),
    sGet<DeliveryRequest[]>("requests/mine"),
    sGet<Wallet>("wallet"),
  ]);

  const active = orders.items.filter((o) => ACTIVE.has(o.status));
  const myTurn = offers.items.filter((o) => o.yourTurn);
  const openTrips = trips.filter((x) => x.status === "Active");
  const openRequests = requests.filter((x) => x.status === "Open");
  const titles = new Map(await Promise.all([...new Set(active.slice(0, 5).map((o) => o.requestId))].map(async (id) => [id, (await publicGet<DeliveryRequest>(`requests/${id}`))?.title] as const)));

  const stat = (icon: React.ReactNode, label: string, value: React.ReactNode, href: string) => (
    <Link href={href} className="block rounded-card focus-visible:outline-offset-4">
      <Card className="flex items-center gap-4 p-5 transition hover:border-brand-200">
        <span className="grid size-11 place-items-center rounded-xl bg-brand-50 text-brand-600">{icon}</span>
        <div><p className="tabular text-2xl font-extrabold leading-none">{value}</p><p className="mt-1 text-sm text-muted">{label}</p></div>
      </Card>
    </Link>
  );

  return (
    <div className="container-page py-8">
      <div className="mb-6 flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="text-2xl font-bold sm:text-3xl">{t("welcome", { name: user?.fullName?.split(" ")[0] ?? "" })}</h1>
          <p className="mt-1 text-muted">{t("subtitle")}</p>
        </div>
        <div className="flex flex-wrap gap-2">
          <Link href="/trips/new" className={buttonClass({ variant: "primary" })}><Plane className="size-4" aria-hidden />{t("postTrip")}</Link>
          <Link href="/requests/new" className={buttonClass({ variant: "accent" })}><ShoppingBag className="size-4" aria-hidden />{t("postRequest")}</Link>
        </div>
      </div>

      <KycNudge />

      <div className="mb-8 grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        {stat(<Package className="size-5" aria-hidden />, t("activeOrders"), active.length, "/orders?status=active")}
        {stat(<Handshake className="size-5" aria-hidden />, t("offersWaiting"), myTurn.length, "/offers?status=Pending")}
        {stat(<Plane className="size-5" aria-hidden />, t("openTrips"), openTrips.length, "/trips/mine")}
        {stat(
          <WalletIcon className="size-5" aria-hidden />,
          t("available"),
          wallet.balances.length === 0 ? "—" : wallet.balances.map((b) => formatMoney(b.available, b.currency, locale)).join(" · "),
          "/wallet",
        )}
      </div>

      <div className="grid gap-6 lg:grid-cols-2">
        <Card>
          <CardHeader className="flex-row items-center justify-between">
            <CardTitle>{t("needsAttention")}</CardTitle>
            {myTurn.length > 0 && <Badge tone="accent">{myTurn.length}</Badge>}
          </CardHeader>
          <CardBody className="space-y-2">
            {myTurn.length === 0 ? <p className="text-sm text-muted">{t("nothingWaiting")}</p> : myTurn.slice(0, 5).map((o) => (
              <Link key={o.id} href={`/offers/${o.id}`} className="flex items-center justify-between gap-3 rounded-xl border border-line p-3 text-sm hover:bg-brand-50">
                <span className="min-w-0 truncate font-medium">{o.request?.title ?? t("offer")}</span>
                <span className="tabular shrink-0 font-bold">{formatMoney(o.reward, o.currency, locale)}</span>
              </Link>
            ))}
          </CardBody>
        </Card>

        <Card>
          <CardHeader className="flex-row items-center justify-between">
            <CardTitle>{t("ordersInProgress")}</CardTitle>
            <Link href="/orders" className="text-sm text-brand-600 hover:underline">{t("viewAll")}</Link>
          </CardHeader>
          <CardBody className="space-y-2">
            {active.length === 0 ? <p className="text-sm text-muted">{t("noOrders")}</p> : active.slice(0, 5).map((o) => (
              <Link key={o.id} href={`/orders/${o.id}`} className="flex items-center justify-between gap-3 rounded-xl border border-line p-3 text-sm hover:bg-brand-50">
                <span className="min-w-0">
                  <span className="block truncate font-medium">{titles.get(o.requestId) ?? t("order")}</span>
                  <span className="text-xs text-muted">{o.yourRole === "traveler" ? t("asTraveler") : t("asRequester")} · {formatMoney(toNumber(o.reward) + toNumber(o.itemPrice), o.currency, locale)}</span>
                </span>
                <StatusBadge status={o.status} />
              </Link>
            ))}
          </CardBody>
        </Card>

        <Card>
          <CardHeader className="flex-row items-center justify-between">
            <CardTitle>{t("yourTrips")}</CardTitle>
            <Link href="/trips/mine" className="text-sm text-brand-600 hover:underline">{t("manage")}</Link>
          </CardHeader>
          <CardBody className="space-y-2">
            {openTrips.length === 0 ? (
              <div className="text-sm text-muted">
                <p>{t("noTrips")}</p>
                <Link href="/trips/new" className="mt-2 inline-flex items-center gap-1 font-semibold text-brand-600 hover:underline"><Plus className="size-4" aria-hidden />{t("postTrip")}</Link>
              </div>
            ) : openTrips.slice(0, 4).map((x) => (
              <Link key={x.id} href={`/trips/${x.id}`} className="flex items-center justify-between gap-3 rounded-xl border border-line p-3 text-sm hover:bg-brand-50">
                <span className="flex items-center gap-1.5 font-medium">{x.originCity}<ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden />{x.destinationCity}</span>
                <span className="text-xs text-muted">{formatDate(x.departureAt, locale)} · {x.availableKg} kg</span>
              </Link>
            ))}
          </CardBody>
        </Card>

        <Card>
          <CardHeader className="flex-row items-center justify-between">
            <CardTitle>{t("yourRequests")}</CardTitle>
            <Link href="/requests/mine" className="text-sm text-brand-600 hover:underline">{t("manage")}</Link>
          </CardHeader>
          <CardBody className="space-y-2">
            {openRequests.length === 0 ? (
              <div className="text-sm text-muted">
                <p>{t("noRequests")}</p>
                <Link href="/requests/new" className="mt-2 inline-flex items-center gap-1 font-semibold text-brand-600 hover:underline"><Plus className="size-4" aria-hidden />{t("postRequest")}</Link>
              </div>
            ) : openRequests.slice(0, 4).map((x) => (
              <Link key={x.id} href={`/requests/${x.id}`} className="flex items-center justify-between gap-3 rounded-xl border border-line p-3 text-sm hover:bg-brand-50">
                <span className="min-w-0 truncate font-medium">{x.title}</span>
                <span className="tabular shrink-0 text-xs font-semibold text-success-600">{formatMoney(x.offeredReward, x.currency, locale)}</span>
              </Link>
            ))}
          </CardBody>
        </Card>
      </div>
    </div>
  );
}
