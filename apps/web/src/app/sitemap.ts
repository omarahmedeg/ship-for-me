import type { MetadataRoute } from "next";
import type { DeliveryRequest, Paged, Trip } from "@shipforme/api-client";
import { publicGet } from "@/lib/server-api";

const site = (process.env.NEXT_PUBLIC_SITE_URL || "http://localhost:3000").replace(/\/$/, "");

export const revalidate = 3600;

export default async function sitemap(): Promise<MetadataRoute.Sitemap> {
  const [trips, requests] = await Promise.all([
    publicGet<Paged<Trip>>("trips", { pageSize: 100 }),
    publicGet<Paged<DeliveryRequest>>("requests", { pageSize: 100 }),
  ]);
  const now = new Date();
  const statics = ["", "/trips", "/requests", "/safety", "/terms", "/privacy", "/prohibited-items"].map((p) => ({ url: `${site}${p}`, lastModified: now, changeFrequency: p === "" || p === "/trips" || p === "/requests" ? ("daily" as const) : ("monthly" as const) }));
  return [
    ...statics,
    ...(trips?.items ?? []).map((t) => ({ url: `${site}/trips/${t.id}`, lastModified: now, changeFrequency: "daily" as const })),
    ...(requests?.items ?? []).map((r) => ({ url: `${site}/requests/${r.id}`, lastModified: now, changeFrequency: "daily" as const })),
  ];
}
