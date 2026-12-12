import type { MetadataRoute } from "next";

const site = process.env.NEXT_PUBLIC_SITE_URL || "http://localhost:3000";

export default function robots(): MetadataRoute.Robots {
  return {
    rules: [{ userAgent: "*", allow: "/", disallow: ["/api/", "/dashboard", "/orders", "/offers", "/messages", "/wallet", "/settings", "/kyc", "/disputes", "/notifications", "/u/", "/login", "/register"] }],
    sitemap: `${site}/sitemap.xml`,
  };
}
