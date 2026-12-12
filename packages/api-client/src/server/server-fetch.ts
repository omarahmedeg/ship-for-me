import { cookies, headers } from "next/headers";
import { redirect } from "next/navigation";
import { ApiError } from "../errors";
import { decodeJwt } from "./jwt";

export interface ServerApiConfig {
  gatewayUrl: string;
  cookiePrefix: string;
  loginPath: string;
}

/**
 * Calls the gateway from a Server Component or Server Action using the session cookie.
 * The Next proxy has already refreshed an expiring token before the page renders.
 */
export async function serverFetch<T>(
  config: ServerApiConfig,
  path: string,
  init: { method?: string; body?: unknown; query?: Record<string, string | number | boolean | undefined | null>; allow404?: boolean } = {},
): Promise<T> {
  const store = await cookies();
  const token = store.get(`${config.cookiePrefix}_at`)?.value;
  const h = await headers();

  const url = new URL(`${config.gatewayUrl.replace(/\/$/, "")}/api/v1/${path.replace(/^\//, "")}`);
  for (const [k, v] of Object.entries(init.query ?? {})) if (v !== undefined && v !== null && v !== "") url.searchParams.set(k, String(v));

  const forwarded = h.get("x-forwarded-for")?.split(",")[0]?.trim();
  const res = await fetch(url, {
    method: init.method ?? "GET",
    headers: {
      accept: "application/json",
      ...(init.body !== undefined ? { "content-type": "application/json" } : {}),
      ...(token ? { authorization: `Bearer ${token}` } : {}),
      ...(forwarded ? { "x-forwarded-for": forwarded } : {}),
      "accept-language": h.get("accept-language") ?? "en",
    },
    body: init.body !== undefined ? JSON.stringify(init.body) : undefined,
    cache: "no-store",
  });

  if (res.status === 401) redirect(config.loginPath);
  if (res.status === 404 && init.allow404) return null as T;
  if (!res.ok) throw await ApiError.fromResponse(res);
  if (res.status === 204) return undefined as T;
  return (await res.json()) as T;
}

/** The signed-in user's id and roles from the token, or a redirect to sign-in. */
export async function requireSession(config: ServerApiConfig, roles?: string[]) {
  const store = await cookies();
  const claims = decodeJwt(store.get(`${config.cookiePrefix}_at`)?.value);
  if (!claims) redirect(config.loginPath);
  const have = Array.isArray(claims.role) ? claims.role : claims.role ? [claims.role] : [];
  if (roles && !roles.some((r) => have.includes(r))) redirect(config.loginPath);
  return { userId: claims.sub, roles: have };
}
