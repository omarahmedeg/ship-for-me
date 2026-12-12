import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { BadgeCheck, CalendarDays, MapPin, Package } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Avatar, Badge, Card, CardBody, CardHeader, CardTitle, EmptyState, StarRating } from "@shipforme/ui";
import type { Paged, Profile, RatingSummary, Review } from "@shipforme/api-client";
import { ListPager, pageOf } from "@/components/list-pager";
import { countryName, formatDate, toNumber } from "@/lib/format";
import { sGet, sGetOrNull } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("profile"))("title"), robots: { index: false, follow: false } };
}

export default async function PublicProfilePage({ params, searchParams }: { params: Promise<{ id: string }>; searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const [{ id }, sp] = await Promise.all([params, searchParams]);
  if (!/^[0-9a-f-]{36}$/i.test(id)) notFound();
  const [profile, summary, reviews, t, locale] = await Promise.all([
    sGetOrNull<Profile>(`profiles/public/${id}`),
    sGetOrNull<RatingSummary>(`reviews/users/${id}/summary`),
    sGetOrNull<Paged<Review>>(`reviews/users/${id}`, { page: pageOf(sp.page), pageSize: 10 }),
    getTranslations("profile"),
    getLocale(),
  ]);
  if (!profile) notFound();

  const verified = profile.kycStatus === "Approved";
  const average = toNumber(summary?.average ?? profile.averageRating);
  const count = toNumber(summary?.count ?? profile.ratingCount);
  const total = Math.max(1, count);
  const place = [profile.city, profile.country ? countryName(profile.country, locale) : null].filter(Boolean).join(", ");

  return (
    <div className="container-page max-w-4xl py-8">
      <Card className="mb-6">
        <CardBody className="flex flex-col gap-5 p-6 sm:flex-row sm:items-center">
          <Avatar name={profile.fullName} size={80} />
          <div className="min-w-0 flex-1">
            <h1 className="flex flex-wrap items-center gap-2 text-2xl font-bold">
              {profile.fullName}
              {verified && <Badge tone="success"><BadgeCheck className="size-3.5" aria-hidden />{t("verified")}</Badge>}
            </h1>
            <p className="mt-2 flex flex-wrap items-center gap-x-4 gap-y-1 text-sm text-muted">
              {place && <span className="inline-flex items-center gap-1"><MapPin className="size-4" aria-hidden />{place}</span>}
              <span className="inline-flex items-center gap-1"><CalendarDays className="size-4" aria-hidden />{t("memberSince", { date: formatDate(profile.memberSince, locale) })}</span>
              <span className="inline-flex items-center gap-1"><Package className="size-4" aria-hidden />{t("completed", { count: toNumber(profile.completedOrders) })}</span>
            </p>
            {profile.languages.length > 0 && <p className="mt-2 text-sm text-ink-soft">{t("speaks", { languages: profile.languages.join(", ") })}</p>}
          </div>
          <div className="text-center sm:text-end">
            <p className="tabular font-display text-4xl font-extrabold">{count > 0 ? average.toFixed(1) : "—"}</p>
            <StarRating value={average} />
            <p className="mt-1 text-xs text-muted">{t("reviewCount", { count })}</p>
          </div>
        </CardBody>
      </Card>

      {profile.bio && (
        <Card className="mb-6"><CardHeader><CardTitle>{t("about")}</CardTitle></CardHeader><CardBody><p className="whitespace-pre-line text-ink-soft">{profile.bio}</p></CardBody></Card>
      )}

      <div className="grid gap-6 md:grid-cols-[16rem_1fr]">
        <Card className="self-start">
          <CardHeader><CardTitle>{t("breakdown")}</CardTitle></CardHeader>
          <CardBody className="space-y-2">
            {[5, 4, 3, 2, 1].map((n) => {
              const c = toNumber(summary?.distribution?.[String(n)] ?? 0);
              return (
                <div key={n} className="flex items-center gap-2 text-sm">
                  <span className="tabular w-3">{n}</span>
                  <div className="h-2 flex-1 overflow-hidden rounded-full bg-canvas"><div className="h-full rounded-full bg-amber-400" style={{ width: `${(c / total) * 100}%` }} /></div>
                  <span className="tabular w-6 text-end text-xs text-muted">{c}</span>
                </div>
              );
            })}
          </CardBody>
        </Card>

        <div>
          <h2 className="mb-3 text-lg font-semibold">{t("reviews")}</h2>
          {!reviews || reviews.items.length === 0 ? (
            <EmptyState title={t("noReviews")} description={t("noReviewsHint")} />
          ) : (
            <ul className="space-y-3">
              {reviews.items.map((r) => (
                <li key={r.id}>
                  <Card className="p-5">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <StarRating value={toNumber(r.rating)} />
                      <span className="text-xs text-muted">{formatDate(r.createdAt, locale)}</span>
                    </div>
                    {r.comment && <p className="mt-2 whitespace-pre-line text-sm">{r.comment}</p>}
                    <p className="mt-2 text-xs text-muted">{t("reviewedBy", { name: r.reviewerName, role: r.revieweeRole === "traveler" ? t("asTraveler") : t("asRequester") })}</p>
                  </Card>
                </li>
              ))}
            </ul>
          )}
          {reviews && <ListPager basePath={`/u/${id}`} params={sp} page={reviews.page} totalPages={reviews.totalPages ?? Math.ceil(reviews.total / reviews.pageSize)} />}
        </div>
      </div>
    </div>
  );
}
