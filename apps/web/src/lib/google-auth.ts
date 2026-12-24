import "server-only";
import { createHash, randomBytes, timingSafeEqual } from "node:crypto";
import { NextResponse, type NextRequest } from "next/server";
import type { AuthResponse } from "@shipforme/api-client/server";
import { LOCALE_COOKIE } from "@/i18n/request";
import { bff, gatewayUrl } from "./bff";
import { safeNext } from "./safe-redirect";

const FLOW_COOKIE = "sfm_google";
const TICKET_COOKIE = "sfm_google_2fa";
const COOKIE_PATH = "/api/auth/google";

const secure = process.env.NODE_ENV === "production";
const cookie = (maxAge: number) => ({ httpOnly: true, sameSite: "lax" as const, secure, path: COOKIE_PATH, maxAge });
const random = () => randomBytes(32).toString("base64url");

/** Read at request time, so Google sign-in can be switched on without rebuilding the image. */
export const googleClientId = () => process.env.GOOGLE_CLIENT_ID || null;

// Behind the ingress the request's own origin is the container's address, so use the public one.
const site = (req: NextRequest) => (process.env.NEXT_PUBLIC_SITE_URL || req.nextUrl.origin).replace(/\/$/, "");
const redirectUri = (req: NextRequest) => `${site(req)}${COOKIE_PATH}/callback`;

interface Flow { state: string; nonce: string; verifier: string; next: string }

function readFlow(req: NextRequest): Flow | null {
  try {
    return JSON.parse(req.cookies.get(FLOW_COOKIE)?.value ?? "") as Flow;
  } catch {
    return null;
  }
}

function sameState(a: string, b: string) {
  const [x, y] = [Buffer.from(a), Buffer.from(b)];
  return x.length === y.length && timingSafeEqual(x, y);
}

async function callIdentity(req: NextRequest, path: string, body: unknown): Promise<{ status: number; data: AuthResponse & { code?: string } }> {
  try {
    const r = await fetch(`${gatewayUrl.replace(/\/$/, "")}/api/v1/${path}`, {
      method: "POST",
      headers: { "content-type": "application/json", ...bff.clientHeaders(req) },
      body: JSON.stringify(body),
      cache: "no-store",
    });
    const fallback = r.status >= 500 ? { code: "unavailable" } : {};
    return { status: r.status, data: { ...fallback, ...(await r.json().catch(() => ({}))) } };
  } catch {
    return { status: 503, data: { code: "unavailable" } as AuthResponse & { code: string } };
  }
}

/** Sends the browser to Google. State ties the answer to this browser; PKCE and the nonce tie the code to this attempt. */
export function startGoogle(req: NextRequest) {
  const clientId = googleClientId();
  if (!clientId) return NextResponse.redirect(`${site(req)}/login?error=google_failed`);

  const flow: Flow = { state: random(), nonce: random(), verifier: random(), next: safeNext(req.nextUrl.searchParams.get("next")) };
  const url = new URL("https://accounts.google.com/o/oauth2/v2/auth");
  url.search = new URLSearchParams({
    client_id: clientId,
    redirect_uri: redirectUri(req),
    response_type: "code",
    scope: "openid email profile",
    state: flow.state,
    nonce: flow.nonce,
    code_challenge: createHash("sha256").update(flow.verifier).digest("base64url"),
    code_challenge_method: "S256",
    prompt: "select_account",
  }).toString();

  const res = NextResponse.redirect(url);
  res.cookies.set(FLOW_COOKIE, JSON.stringify(flow), cookie(600));
  return res;
}

export async function finishGoogle(req: NextRequest) {
  const flow = readFlow(req);
  const next = safeNext(flow?.next);
  const query = req.nextUrl.searchParams;

  const go = (path: string) => {
    const res = NextResponse.redirect(`${site(req)}${path}`);
    res.cookies.set(FLOW_COOKIE, "", cookie(0));
    return res;
  };
  const login = (params: Record<string, string>) => go(`/login?${new URLSearchParams({ ...params, next })}`);

  const state = query.get("state");
  if (!flow || !state || !sameState(state, flow.state)) return login({ error: "google_expired" });
  if (query.get("error")) return login({ error: query.get("error") === "access_denied" ? "google_cancelled" : "google_failed" });
  const code = query.get("code");
  if (!code) return login({ error: "google_failed" });

  const { status, data } = await callIdentity(req, "auth/google", {
    code,
    codeVerifier: flow.verifier,
    redirectUri: redirectUri(req),
    nonce: flow.nonce,
    locale: req.cookies.get(LOCALE_COOKIE)?.value === "ar" ? "ar" : "en",
  });
  if (status !== 200) return login({ error: data.code ?? "google_failed" });

  if (data.requiresTwoFactor && data.twoFactorTicket) {
    const res = login({ twoFactor: "google" });
    res.cookies.set(TICKET_COOKIE, data.twoFactorTicket, cookie(300));
    return res;
  }

  const res = go(next);
  bff.writeSession(res, data);
  return res;
}

export async function finishGoogleTwoFactor(req: NextRequest) {
  const ticket = req.cookies.get(TICKET_COOKIE)?.value;
  if (!ticket) return NextResponse.json({ code: "google_expired" }, { status: 401 });

  const body = await req.json().catch(() => ({}));
  const { status, data } = await callIdentity(req, "auth/google/two-factor", {
    ticket,
    twoFactorCode: body.twoFactorCode || null,
    recoveryCode: body.recoveryCode || null,
  });
  if (status !== 200) return NextResponse.json(data, { status });

  const res = NextResponse.json({ requiresTwoFactor: false, user: data.user });
  bff.writeSession(res, data);
  res.cookies.set(TICKET_COOKIE, "", cookie(0));
  return res;
}
