import { NextResponse, type NextRequest } from "next/server";
import { bff } from "@/lib/bff";

/** Pages that need a signed-in user. Everything else (landing, search, trip and request details, profiles) is public. */
const PROTECTED = [
  /^\/dashboard/, /^\/trips\/(new|mine)/, /^\/trips\/[^/]+\/edit/, /^\/requests\/(new|mine)/, /^\/requests\/[^/]+\/edit/,
  /^\/offers/, /^\/orders/, /^\/messages/, /^\/wallet/, /^\/notifications/, /^\/settings/, /^\/kyc/, /^\/disputes/,
];
const AUTH_PAGES = [/^\/login/, /^\/register/, /^\/forgot-password/];

export async function proxy(req: NextRequest) {
  const { pathname, search } = req.nextUrl;
  const state = await bff.refreshForPage(req);

  if (!state.signedIn && PROTECTED.some((r) => r.test(pathname))) {
    const url = req.nextUrl.clone();
    url.pathname = "/login";
    url.search = `?next=${encodeURIComponent(pathname + search)}`;
    const res = NextResponse.redirect(url);
    if ("invalid" in state && state.invalid) bff.clearSession(res);
    return res;
  }
  if (state.signedIn && AUTH_PAGES.some((r) => r.test(pathname))) {
    const next = req.nextUrl.searchParams.get("next");
    const url = req.nextUrl.clone();
    url.pathname = next && next.startsWith("/") && !next.startsWith("//") ? next : "/dashboard";
    url.search = "";
    return NextResponse.redirect(url);
  }

  // Server Components in this same request must see the refreshed tokens, not the expired cookie.
  const headers = new Headers(req.headers);
  if (state.auth?.accessToken && state.auth.refreshToken) {
    const { at, rt } = bff.cookieNames;
    const jar = new Map(req.cookies.getAll().map((c) => [c.name, c.value]));
    jar.set(at, state.auth.accessToken);
    jar.set(rt, state.auth.refreshToken);
    headers.set("cookie", [...jar].map(([k, v]) => `${k}=${v}`).join("; "));
  }

  const res = NextResponse.next({ request: { headers } });
  if (state.auth) bff.writeSession(res, state.auth);

  // A stable device id lets the fraud rules recognise one browser across accounts without fingerprinting.
  if (!req.cookies.get(bff.deviceCookie)) {
    res.cookies.set(bff.deviceCookie, crypto.randomUUID(), { httpOnly: true, sameSite: "lax", secure: process.env.NODE_ENV === "production", path: "/", maxAge: 400 * 86400 });
  }
  return res;
}

export const config = {
  matcher: ["/((?!api/|_next/|favicon.ico|sw.js|.*\\.(?:png|jpg|jpeg|svg|webp|ico|txt|xml|woff2?)$).*)"],
};
