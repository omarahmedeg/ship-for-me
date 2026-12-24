import { NextResponse, type NextRequest } from "next/server";
import { decodeJwt, isFresh, rolesOf } from "./jwt";

export interface BffConfig {
  /** Base URL of the API gateway, e.g. http://localhost:5100 */
  gatewayUrl: string;
  /** Cookie name prefix so the public site and the admin console can be signed in independently. */
  cookiePrefix: string;
  /** When set, only users holding one of these roles may sign in (admin console). */
  requireRoles?: string[];
  /** Overrides secure-cookie detection. Defaults to NODE_ENV === "production". */
  secureCookies?: boolean;
}

export interface AuthResponse {
  accessToken?: string | null;
  refreshToken?: string | null;
  expiresIn: number;
  requiresTwoFactor: boolean;
  twoFactorTicket?: string | null;
  user?: { id: string; email: string; fullName: string; roles: string[]; locale: string } | null;
}

const DEVICE_COOKIE = "sfm_did";
const REFRESH_DAYS = 30;

// One refresh at a time per refresh token: refresh tokens rotate, and a second concurrent use would look like theft.
const inflight = new Map<string, Promise<AuthResponse | null>>();

export function createBff(config: BffConfig) {
  const secure = config.secureCookies ?? process.env.NODE_ENV === "production";
  const at = `${config.cookiePrefix}_at`;
  const rt = `${config.cookiePrefix}_rt`;
  const api = (path: string) => `${config.gatewayUrl.replace(/\/$/, "")}/api/v1/${path.replace(/^\//, "")}`;

  const cookieOpts = (maxAge: number) => ({ httpOnly: true, sameSite: "lax" as const, secure, path: "/", maxAge });

  function clientHeaders(req: NextRequest): Record<string, string> {
    const forwarded = req.headers.get("x-forwarded-for")?.split(",")[0]?.trim();
    const headers: Record<string, string> = {};
    if (forwarded) headers["x-forwarded-for"] = forwarded;
    const ua = req.headers.get("user-agent");
    if (ua) headers["user-agent"] = ua;
    const device = req.cookies.get(DEVICE_COOKIE)?.value;
    if (device) headers["x-device-id"] = device;
    const lang = req.headers.get("accept-language");
    if (lang) headers["accept-language"] = lang;
    return headers;
  }

  function writeSession(res: NextResponse, auth: AuthResponse) {
    if (!auth.accessToken || !auth.refreshToken) return;
    res.cookies.set(at, auth.accessToken, cookieOpts(Math.max(auth.expiresIn, 60)));
    res.cookies.set(rt, auth.refreshToken, cookieOpts(REFRESH_DAYS * 86400));
  }

  function clearSession(res: NextResponse) {
    res.cookies.set(at, "", { ...cookieOpts(0) });
    res.cookies.set(rt, "", { ...cookieOpts(0) });
  }

  async function refresh(req: NextRequest, refreshToken: string): Promise<AuthResponse | null> {
    const existing = inflight.get(refreshToken);
    if (existing) return existing;

    const run = (async () => {
      try {
        const r = await fetch(api("auth/refresh"), {
          method: "POST",
          headers: { "content-type": "application/json", ...clientHeaders(req) },
          body: JSON.stringify({ refreshToken }),
          cache: "no-store",
        });
        if (!r.ok) return null;
        return (await r.json()) as AuthResponse;
      } catch {
        return null;
      } finally {
        setTimeout(() => inflight.delete(refreshToken), 5000);
      }
    })();
    inflight.set(refreshToken, run);
    return run;
  }

  /** Returns a usable access token for this request, refreshing it when needed. `auth` is set when cookies must be rewritten. */
  async function ensureToken(req: NextRequest): Promise<{ token?: string; auth?: AuthResponse; expired: boolean }> {
    const current = req.cookies.get(at)?.value;
    if (isFresh(current)) return { token: current, expired: false };
    const refreshToken = req.cookies.get(rt)?.value;
    if (!refreshToken) return { expired: !!current };
    const auth = await refresh(req, refreshToken);
    if (!auth?.accessToken) return { expired: true };
    return { token: auth.accessToken, auth, expired: false };
  }

  // ------------------------------------------------------------------------ route handlers

  const login = async (req: NextRequest) => {
    const body = await req.json().catch(() => null);
    if (!body?.email || !body?.password) return NextResponse.json({ code: "bad_request", detail: "Email and password are required." }, { status: 400 });

    const r = await fetch(api("auth/login"), {
      method: "POST",
      headers: { "content-type": "application/json", ...clientHeaders(req) },
      body: JSON.stringify({
        email: body.email,
        password: body.password,
        twoFactorCode: body.twoFactorCode || null,
        recoveryCode: body.recoveryCode || null,
      }),
      cache: "no-store",
    });
    const data = await r.json().catch(() => ({}));
    if (!r.ok) return NextResponse.json(data, { status: r.status });

    const auth = data as AuthResponse;
    if (auth.requiresTwoFactor) return NextResponse.json({ requiresTwoFactor: true });

    if (config.requireRoles && !(auth.user?.roles ?? []).some((x) => config.requireRoles!.includes(x))) {
      // Not staff: discard the session we just created.
      await fetch(api("auth/logout"), {
        method: "POST",
        headers: { "content-type": "application/json", authorization: `Bearer ${auth.accessToken}` },
        body: JSON.stringify({ refreshToken: auth.refreshToken }),
      }).catch(() => undefined);
      return NextResponse.json({ code: "forbidden", detail: "This account cannot access the admin console." }, { status: 403 });
    }

    const res = NextResponse.json({ requiresTwoFactor: false, user: auth.user });
    writeSession(res, auth);
    return res;
  };

  const logout = async (req: NextRequest) => {
    const token = req.cookies.get(at)?.value;
    const refreshToken = req.cookies.get(rt)?.value;
    if (token || refreshToken) {
      await fetch(api("auth/logout"), {
        method: "POST",
        headers: { "content-type": "application/json", ...(token ? { authorization: `Bearer ${token}` } : {}) },
        body: JSON.stringify({ refreshToken }),
      }).catch(() => undefined);
    }
    const res = NextResponse.json({ ok: true });
    clearSession(res);
    return res;
  };

  /** The current user, or `{ user: null }`. Cheap enough to call on every page load. */
  const session = async (req: NextRequest) => {
    const { token, auth, expired } = await ensureToken(req);
    if (!token) {
      const res = NextResponse.json({ user: null });
      if (expired) clearSession(res);
      return res;
    }
    const r = await fetch(api("account/me"), { headers: { authorization: `Bearer ${token}` }, cache: "no-store" });
    const res = r.ok ? NextResponse.json({ user: await r.json() }) : NextResponse.json({ user: null });
    if (r.ok && auth) writeSession(res, auth);
    if (!r.ok && r.status === 401) clearSession(res);
    return res;
  };

  /** Hands the browser a short-lived token for SignalR (WebSockets cannot use the cookie through the Next server). */
  const wsToken = async (req: NextRequest) => {
    const { token, auth } = await ensureToken(req);
    if (!token) return NextResponse.json({ code: "unauthorized" }, { status: 401 });
    const res = NextResponse.json({ token, expires: decodeJwt(token)?.exp ?? 0 }, { headers: { "cache-control": "no-store" } });
    if (auth) writeSession(res, auth);
    return res;
  };

  /** Forces a token refresh now, so claims that changed server-side (for example two-factor enabled) show up immediately. */
  const reauth = async (req: NextRequest) => {
    const refreshToken = req.cookies.get(rt)?.value;
    if (!refreshToken) return NextResponse.json({ code: "unauthorized" }, { status: 401 });
    const auth = await refresh(req, refreshToken);
    if (!auth?.accessToken) { const res = NextResponse.json({ code: "unauthorized" }, { status: 401 }); clearSession(res); return res; }
    const res = NextResponse.json({ ok: true, twoFactor: decodeJwt(auth.accessToken)?.tfa === "1" });
    writeSession(res, auth);
    return res;
  };

  const BLOCKED = /^auth\/(login|refresh|logout|google(\/.*)?)$/i;

  /** Forwards /api/v1/* to the gateway, attaching the bearer token from the session cookie. */
  const proxy = async (req: NextRequest, ctx: { params: Promise<{ path: string[] }> }) => {
    const { path } = await ctx.params;
    const joined = path.join("/");
    if (BLOCKED.test(joined)) return NextResponse.json({ code: "not_found" }, { status: 404 });

    const { token, auth } = await ensureToken(req);
    const headers: Record<string, string> = { ...clientHeaders(req) };
    for (const h of ["content-type", "idempotency-key", "if-match", "accept"]) {
      const v = req.headers.get(h);
      if (v) headers[h] = v;
    }
    if (token) headers.authorization = `Bearer ${token}`;

    const hasBody = !["GET", "HEAD"].includes(req.method);
    const upstream = await fetch(`${api(joined)}${req.nextUrl.search}`, {
      method: req.method,
      headers,
      body: hasBody ? await req.arrayBuffer() : undefined,
      cache: "no-store",
      redirect: "manual",
    }).catch(() => null);

    if (!upstream) return NextResponse.json({ code: "unavailable", detail: "The service is unreachable. Please try again." }, { status: 503 });

    const out = new Headers();
    for (const h of ["content-type", "retry-after", "idempotent-replay", "x-request-id", "ratelimit-remaining"]) {
      const v = upstream.headers.get(h);
      if (v) out.set(h, v);
    }
    out.set("cache-control", "no-store");
    const res = new NextResponse(upstream.status === 204 ? null : upstream.body, { status: upstream.status, headers: out });
    if (auth) writeSession(res, auth);
    if (upstream.status === 401 && !token) clearSession(res);
    return res;
  };

  /** For the Next proxy (middleware): refreshes the session before a page renders and exposes the roles for guards. */
  async function refreshForPage(req: NextRequest) {
    const current = req.cookies.get(at)?.value;
    if (isFresh(current)) { const claims = decodeJwt(current); return { signedIn: true, roles: rolesOf(claims), twoFactor: claims?.tfa === "1", auth: undefined }; }
    const refreshToken = req.cookies.get(rt)?.value;
    if (!refreshToken) return { signedIn: false, roles: [] as string[], twoFactor: false, auth: undefined };
    const auth = await refresh(req, refreshToken);
    if (!auth?.accessToken) return { signedIn: false, roles: [] as string[], twoFactor: false, auth: undefined, invalid: true };
    const fresh = decodeJwt(auth.accessToken); return { signedIn: true, roles: rolesOf(fresh), twoFactor: fresh?.tfa === "1", auth };
  }

  return { login, logout, session, reauth, wsToken, proxy, refreshForPage, clientHeaders, writeSession, clearSession, cookieNames: { at, rt }, deviceCookie: DEVICE_COOKIE };
}

export type Bff = ReturnType<typeof createBff>;
