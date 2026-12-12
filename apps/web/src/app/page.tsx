import Link from "next/link";
import { ArrowRight, BadgeCheck, KeyRound, Landmark, Plane, Scale, ShoppingBag } from "lucide-react";
import { getTranslations } from "next-intl/server";
import { buttonClass } from "@shipforme/ui";
import type { DeliveryRequest, Paged, Trip } from "@shipforme/api-client";
import { CountrySelect } from "@/components/country-select";
import { RequestCard, TripCard } from "@/components/marketplace";
import { publicGet } from "@/lib/server-api";

export default async function HomePage() {
  const [t, trips, requests] = await Promise.all([
    getTranslations("home"),
    publicGet<Paged<Trip>>("trips", { pageSize: 3 }),
    publicGet<Paged<DeliveryRequest>>("requests", { pageSize: 3 }),
  ]);

  const requesterSteps = ["r1", "r2", "r3"] as const;
  const travelerSteps = ["t1", "t2", "t3"] as const;
  const protections = [
    { icon: Landmark, key: "escrow" },
    { icon: BadgeCheck, key: "verified" },
    { icon: KeyRound, key: "code" },
    { icon: Scale, key: "disputes" },
  ] as const;

  return (
    <>
      <section className="relative overflow-hidden bg-brand-900 text-white">
        <div className="absolute inset-0 opacity-30 [background:radial-gradient(60rem_30rem_at_80%_-10%,var(--color-accent-500),transparent),radial-gradient(40rem_30rem_at_0%_100%,var(--color-brand-500),transparent)]" aria-hidden />
        <div className="container-page relative grid gap-10 py-16 lg:grid-cols-[1.15fr_1fr] lg:items-center lg:py-24">
          <div>
            <p className="mb-4 inline-flex items-center gap-2 rounded-full bg-white/10 px-3 py-1 text-sm font-medium">
              <Plane className="size-4" aria-hidden />{t("eyebrow")}
            </p>
            <h1 className="text-4xl font-extrabold leading-[1.1] sm:text-5xl">{t("headline")}</h1>
            <p className="mt-5 max-w-xl text-lg text-white/80">{t("subhead")}</p>
            <div className="mt-8 flex flex-wrap gap-3">
              <Link href="/requests/new" className={buttonClass({ variant: "accent", size: "lg" })}><ShoppingBag className="size-5" aria-hidden />{t("ctaRequest")}</Link>
              <Link href="/trips/new" className={buttonClass({ variant: "secondary", size: "lg" })}><Plane className="size-5" aria-hidden />{t("ctaTrip")}</Link>
            </div>
          </div>

          <form action="/trips" method="get" role="search" aria-label={t("searchLabel")} className="rounded-card bg-surface p-5 text-ink shadow-pop">
            <h2 className="text-lg font-bold">{t("searchTitle")}</h2>
            <div className="mt-4 grid gap-3">
              <div>
                <label htmlFor="home-from" className="mb-1.5 block text-sm font-medium">{t("from")}</label>
                <CountrySelect id="home-from" name="originCountry" placeholder={t("anywhere")} />
              </div>
              <div>
                <label htmlFor="home-to" className="mb-1.5 block text-sm font-medium">{t("to")}</label>
                <CountrySelect id="home-to" name="destinationCountry" placeholder={t("anywhere")} />
              </div>
            </div>
            <div className="mt-5 grid gap-2 sm:grid-cols-2">
              <button type="submit" className={buttonClass({ variant: "primary" })}>{t("findTravelers")}</button>
              <button type="submit" formAction="/requests" className={buttonClass({ variant: "secondary" })}>{t("findRequests")}</button>
            </div>
          </form>
        </div>
      </section>

      <section id="how-it-works" className="container-page scroll-mt-20 py-16">
        <div className="mx-auto max-w-2xl text-center">
          <h2 className="text-3xl font-bold">{t("howTitle")}</h2>
          <p className="mt-3 text-muted">{t("howSubtitle")}</p>
        </div>
        <div className="mt-10 grid gap-6 md:grid-cols-2">
          {[
            { id: "requester", icon: ShoppingBag, steps: requesterSteps },
            { id: "traveler", icon: Plane, steps: travelerSteps },
          ].map((col) => (
            <div key={col.id} className="rounded-card border border-line bg-surface p-6 shadow-card">
              <h3 className="flex items-center gap-2 text-xl font-bold"><col.icon className="size-5 text-brand-600" aria-hidden />{t(`${col.id}Title`)}</h3>
              <ol className="mt-5 space-y-5">
                {col.steps.map((s, i) => (
                  <li key={s} className="flex gap-4">
                    <span className="grid size-8 shrink-0 place-items-center rounded-full bg-brand-50 text-sm font-bold text-brand-700">{i + 1}</span>
                    <div><p className="font-semibold">{t(`steps.${s}.title`)}</p><p className="mt-0.5 text-sm text-muted">{t(`steps.${s}.body`)}</p></div>
                  </li>
                ))}
              </ol>
            </div>
          ))}
        </div>
      </section>

      <section className="bg-canvas py-16">
        <div className="container-page">
          <div className="mx-auto max-w-2xl text-center">
            <h2 className="text-3xl font-bold">{t("safeTitle")}</h2>
            <p className="mt-3 text-muted">{t("safeSubtitle")}</p>
          </div>
          <div className="mt-10 grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
            {protections.map(({ icon: Icon, key }) => (
              <div key={key} className="rounded-card border border-line bg-surface p-5">
                <span className="grid size-11 place-items-center rounded-xl bg-brand-50 text-brand-600"><Icon className="size-5" aria-hidden /></span>
                <h3 className="mt-4 font-semibold">{t(`protect.${key}.title`)}</h3>
                <p className="mt-1.5 text-sm text-muted">{t(`protect.${key}.body`)}</p>
              </div>
            ))}
          </div>
          <p className="mt-6 text-center text-sm text-muted">{t("feesNote")} <Link href="/safety" className="font-semibold text-brand-600 hover:underline">{t("learnSafety")}</Link></p>
        </div>
      </section>

      {trips && trips.items.length > 0 && (
        <section className="container-page py-16">
          <div className="mb-6 flex items-end justify-between gap-3">
            <h2 className="text-2xl font-bold">{t("latestTrips")}</h2>
            <Link href="/trips" className="inline-flex items-center gap-1 text-sm font-semibold text-brand-600 hover:underline">{t("seeAll")}<ArrowRight className="size-4 rtl:rotate-180" aria-hidden /></Link>
          </div>
          <div className="grid gap-4 md:grid-cols-3">{trips.items.map((x) => <TripCard key={x.id} trip={x} />)}</div>
        </section>
      )}

      {requests && requests.items.length > 0 && (
        <section className="container-page pb-16">
          <div className="mb-6 flex items-end justify-between gap-3">
            <h2 className="text-2xl font-bold">{t("latestRequests")}</h2>
            <Link href="/requests" className="inline-flex items-center gap-1 text-sm font-semibold text-brand-600 hover:underline">{t("seeAll")}<ArrowRight className="size-4 rtl:rotate-180" aria-hidden /></Link>
          </div>
          <div className="grid gap-4 md:grid-cols-3">{requests.items.map((x) => <RequestCard key={x.id} request={x} />)}</div>
        </section>
      )}

      <section className="container-page pb-20">
        <div className="rounded-card bg-brand-600 px-6 py-12 text-center text-white sm:px-12">
          <h2 className="text-3xl font-bold">{t("finalTitle")}</h2>
          <p className="mx-auto mt-3 max-w-xl text-white/85">{t("finalBody")}</p>
          <Link href="/register" className={buttonClass({ variant: "accent", size: "lg", className: "mt-7" })}>{t("finalCta")}</Link>
        </div>
      </section>
    </>
  );
}
