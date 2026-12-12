import "server-only";
import { serverFetch, requireSession } from "@shipforme/api-client/server";
import { serverApiConfig } from "./bff";

type Query = Record<string, string | number | boolean | undefined | null>;

/** GET from the gateway in a Server Component, using the signed-in user's cookie when there is one. */
export const sGet = <T>(path: string, query?: Query) => serverFetch<T>(serverApiConfig, path, { query });
export const sGetOrNull = <T>(path: string, query?: Query) => serverFetch<T | null>(serverApiConfig, path, { query, allow404: true });
export const sPost = <T>(path: string, body?: unknown) => serverFetch<T>(serverApiConfig, path, { method: "POST", body });
export const session = () => requireSession(serverApiConfig);

/** Public data (trip and request search, profiles, reviews) must work for signed-out visitors, so 401 is not a redirect there. */
export async function publicGet<T>(path: string, query?: Query): Promise<T | null> {
  const url = new URL(`${serverApiConfig.gatewayUrl.replace(/\/$/, "")}/api/v1/${path}`);
  for (const [k, v] of Object.entries(query ?? {})) if (v !== undefined && v !== null && v !== "") url.searchParams.set(k, String(v));
  try {
    const res = await fetch(url, { headers: { accept: "application/json" }, next: { revalidate: 30 } });
    return res.ok ? ((await res.json()) as T) : null;
  } catch {
    return null;
  }
}
