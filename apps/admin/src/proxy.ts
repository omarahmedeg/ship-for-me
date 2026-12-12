import { NextResponse, type NextRequest } from "next/server";
import { STAFF_ROLES, bff } from "@/lib/bff";

export async function proxy(req: NextRequest) {
  const { pathname, search } = req.nextUrl;
  const state = await bff.refreshForPage(req);
  const staff = state.signedIn && state.roles.some((r) => STAFF_ROLES.includes(r));

  if (pathname === "/login") {
    if (staff) return NextResponse.redirect(new URL("/", req.url));
    return NextResponse.next();
  }
  if (!staff) {
    const url = req.nextUrl.clone();
    url.pathname = "/login";
    url.search = pathname === "/" ? "" : `?next=${encodeURIComponent(pathname + search)}`;
    const res = NextResponse.redirect(url);
    if (state.signedIn || ("invalid" in state && state.invalid)) bff.clearSession(res);
    return res;
  }

  // Staff must have two-factor authentication on. The services enforce the same rule (Security:RequireStaffTwoFactor);
  // this just sends them to the one page where they can fix it instead of showing a wall of 403s.
  if (process.env.REQUIRE_STAFF_2FA === "true" && !state.twoFactor && pathname !== "/security") {
    return NextResponse.redirect(new URL("/security", req.url));
  }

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
  return res;
}

export const config = {
  matcher: ["/((?!api/|_next/|favicon.ico|.*\\.(?:png|jpg|jpeg|svg|webp|ico|txt|xml|woff2?)$).*)"],
};
