import type { Metadata } from "next";
import Link from "next/link";
import { Package, SearchX } from "lucide-react";
import { getTranslations } from "next-intl/server";
import { Button, EmptyState, Input, Label, Select, buttonClass } from "@shipforme/ui";
import { ITEM_CATEGORIES, type DeliveryRequest, type Paged } from "@shipforme/api-client";
import { CountrySelect } from "@/components/country-select";
import { RequestCard } from "@/components/marketplace";
import { ListPager, first, pageOf } from "@/components/list-pager";
import { publicGet } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("requests"))("title") };
}

type SearchParams = Record<string, string | string[] | undefined>;

export default async function RequestsPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const sp = await searchParams;
  const [t, c] = await Promise.all([getTranslations("requests"), getTranslations("categories")]);
  const page = pageOf(sp.page);
  const data = await publicGet<Paged<DeliveryRequest>>("requests", {
    originCountry: first(sp.originCountry),
    destinationCountry: first(sp.destinationCountry),
    originCity: first(sp.originCity),
    destinationCity: first(sp.destinationCity),
    category: first(sp.category),
    maxWeightKg: first(sp.maxWeightKg),
    minReward: first(sp.minReward),
    q: first(sp.q),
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
        <Link href="/requests/new" className={buttonClass({ variant: "accent" })}><Package className="size-4" aria-hidden />{t("postRequest")}</Link>
      </div>

      <form method="get" className="mb-8 grid gap-3 rounded-card border border-line bg-surface p-4 shadow-card sm:grid-cols-2 lg:grid-cols-4" role="search" aria-label={t("title")}>
        <div className="sm:col-span-2"><Label htmlFor="q">{t("keyword")}</Label><Input id="q" name="q" defaultValue={first(sp.q)} placeholder={t("keywordPlaceholder")} /></div>
        <div>
          <Label htmlFor="category">{t("category")}</Label>
          <Select id="category" name="category" defaultValue={first(sp.category) ?? ""}>
            <option value="">{t("anyCategory")}</option>
            {ITEM_CATEGORIES.map((k) => <option key={k} value={k}>{c(k)}</option>)}
          </Select>
        </div>
        <div>
          <Label htmlFor="sort">{t("sort")}</Label>
          <Select id="sort" name="sort" defaultValue={first(sp.sort) ?? ""}>
            <option value="">{t("sortNewest")}</option>
            <option value="reward">{t("sortReward")}</option>
            <option value="deadline">{t("sortDeadline")}</option>
          </Select>
        </div>
        <div><Label htmlFor="originCountry">{t("fromCountry")}</Label><CountrySelect id="originCountry" name="originCountry" defaultValue={first(sp.originCountry) ?? ""} allowAny /></div>
        <div><Label htmlFor="originCity">{t("fromCity")}</Label><Input id="originCity" name="originCity" defaultValue={first(sp.originCity)} /></div>
        <div><Label htmlFor="destinationCountry">{t("toCountry")}</Label><CountrySelect id="destinationCountry" name="destinationCountry" defaultValue={first(sp.destinationCountry) ?? ""} allowAny /></div>
        <div><Label htmlFor="destinationCity">{t("toCity")}</Label><Input id="destinationCity" name="destinationCity" defaultValue={first(sp.destinationCity)} /></div>
        <div><Label htmlFor="maxWeightKg">{t("maxWeight")}</Label><Input id="maxWeightKg" name="maxWeightKg" type="number" min={0} step="0.5" inputMode="decimal" defaultValue={first(sp.maxWeightKg)} /></div>
        <div><Label htmlFor="minReward">{t("minReward")}</Label><Input id="minReward" name="minReward" type="number" min={0} step="1" inputMode="decimal" defaultValue={first(sp.minReward)} /></div>
        <div className="flex items-end gap-2 sm:col-span-2">
          <Button type="submit" className="flex-1">{t("apply")}</Button>
          {hasFilters && <Link href="/requests" className={buttonClass({ variant: "secondary" })}>{t("reset")}</Link>}
        </div>
      </form>

      {!data ? (
        <EmptyState icon={<SearchX className="size-6" />} title={t("loadFailed")} />
      ) : data.items.length === 0 ? (
        <EmptyState icon={<Package className="size-6" />} title={t("noResults")} description={t("noResultsHint")} action={<Link href="/trips/new" className={buttonClass({})}>{t("postTripInstead")}</Link>} />
      ) : (
        <>
          <p className="mb-4 text-sm text-muted">{t("count", { count: data.total })}</p>
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {data.items.map((r) => <RequestCard key={r.id} request={r} />)}
          </div>
          <ListPager basePath="/requests" params={sp} page={data.page} totalPages={data.totalPages ?? Math.ceil(data.total / data.pageSize)} />
        </>
      )}
    </div>
  );
}
