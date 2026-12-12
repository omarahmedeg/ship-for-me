import type { Metadata } from "next";
import Link from "next/link";
import { Plane, SearchX } from "lucide-react";
import { getTranslations } from "next-intl/server";
import { Button, EmptyState, Input, Label, Select, buttonClass } from "@shipforme/ui";
import type { Paged, Trip } from "@shipforme/api-client";
import { CountrySelect } from "@/components/country-select";
import { TripCard } from "@/components/marketplace";
import { ListPager, first, pageOf } from "@/components/list-pager";
import { publicGet } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("trips"))("title") };
}

type SearchParams = Record<string, string | string[] | undefined>;

export default async function TripsPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const sp = await searchParams;
  const t = await getTranslations("trips");
  const page = pageOf(sp.page);
  const data = await publicGet<Paged<Trip>>("trips", {
    originCountry: first(sp.originCountry),
    destinationCountry: first(sp.destinationCountry),
    originCity: first(sp.originCity),
    destinationCity: first(sp.destinationCity),
    from: first(sp.from),
    to: first(sp.to),
    minKg: first(sp.minKg),
    maxPricePerKg: first(sp.maxPricePerKg),
    verifiedOnly: first(sp.verifiedOnly) === "true" ? true : undefined,
    sort: first(sp.sort),
    page,
    pageSize: 12,
  });
  const hasFilters = Object.keys(sp).some((k) => k !== "page" && first(sp[k]));

  return (
    <div className="container-page py-8">
      <div className="mb-6 flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="text-2xl font-bold sm:text-3xl">{t("title")}</h1>
          <p className="mt-1 max-w-2xl text-muted">{t("subtitle")}</p>
        </div>
        <Link href="/trips/new" className={buttonClass({ variant: "accent" })}><Plane className="size-4" aria-hidden />{t("postTrip")}</Link>
      </div>

      <form method="get" className="mb-8 grid gap-3 rounded-card border border-line bg-surface p-4 shadow-card sm:grid-cols-2 lg:grid-cols-4" role="search" aria-label={t("title")}>
        <div><Label htmlFor="originCountry">{t("fromCountry")}</Label><CountrySelect id="originCountry" name="originCountry" defaultValue={first(sp.originCountry) ?? ""} allowAny /></div>
        <div><Label htmlFor="originCity">{t("fromCity")}</Label><Input id="originCity" name="originCity" defaultValue={first(sp.originCity)} /></div>
        <div><Label htmlFor="destinationCountry">{t("toCountry")}</Label><CountrySelect id="destinationCountry" name="destinationCountry" defaultValue={first(sp.destinationCountry) ?? ""} allowAny /></div>
        <div><Label htmlFor="destinationCity">{t("toCity")}</Label><Input id="destinationCity" name="destinationCity" defaultValue={first(sp.destinationCity)} /></div>
        <div><Label htmlFor="from">{t("departAfter")}</Label><Input id="from" name="from" type="date" defaultValue={first(sp.from)} /></div>
        <div><Label htmlFor="to">{t("departBefore")}</Label><Input id="to" name="to" type="date" defaultValue={first(sp.to)} /></div>
        <div><Label htmlFor="minKg">{t("minSpace")}</Label><Input id="minKg" name="minKg" type="number" min={0} step="0.5" inputMode="decimal" defaultValue={first(sp.minKg)} /></div>
        <div><Label htmlFor="maxPricePerKg">{t("maxPrice")}</Label><Input id="maxPricePerKg" name="maxPricePerKg" type="number" min={0} step="0.5" inputMode="decimal" defaultValue={first(sp.maxPricePerKg)} /></div>
        <div>
          <Label htmlFor="sort">{t("sort")}</Label>
          <Select id="sort" name="sort" defaultValue={first(sp.sort) ?? ""}>
            <option value="">{t("sortSoonest")}</option>
            <option value="price">{t("sortPrice")}</option>
            <option value="trust">{t("sortTrust")}</option>
            <option value="newest">{t("sortNewest")}</option>
          </Select>
        </div>
        <label className="flex items-center gap-2 self-end pb-2 text-sm">
          <input type="checkbox" name="verifiedOnly" value="true" defaultChecked={first(sp.verifiedOnly) === "true"} className="size-4 accent-brand-600" />
          {t("verifiedOnly")}
        </label>
        <div className="flex items-end gap-2 sm:col-span-2">
          <Button type="submit" className="flex-1">{t("apply")}</Button>
          {hasFilters && <Link href="/trips" className={buttonClass({ variant: "secondary" })}>{t("reset")}</Link>}
        </div>
      </form>

      {!data ? (
        <EmptyState icon={<SearchX className="size-6" />} title={t("loadFailed")} />
      ) : data.items.length === 0 ? (
        <EmptyState
          icon={<Plane className="size-6" />}
          title={t("noResults")}
          description={t("noResultsHint")}
          action={<Link href="/requests/new" className={buttonClass({})}>{t("postRequestInstead")}</Link>}
        />
      ) : (
        <>
          <p className="mb-4 text-sm text-muted">{t("count", { count: data.total })}</p>
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {data.items.map((trip) => <TripCard key={trip.id} trip={trip} />)}
          </div>
          <ListPager basePath="/trips" params={sp} page={data.page} totalPages={data.totalPages ?? Math.ceil(data.total / data.pageSize)} />
        </>
      )}
    </div>
  );
}
