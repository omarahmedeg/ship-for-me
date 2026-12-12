import { ApiError } from "./errors";

type Query = Record<string, string | number | boolean | undefined | null | string[]>;

export function newIdempotencyKey(): string {
  return globalThis.crypto?.randomUUID?.() ?? `${Date.now()}-${Math.random().toString(16).slice(2)}`;
}

function buildUrl(path: string, query?: Query) {
  const url = new URL(`/api/v1/${path.replace(/^\//, "")}`, typeof window === "undefined" ? "http://localhost" : window.location.origin);
  for (const [k, v] of Object.entries(query ?? {})) {
    if (v === undefined || v === null || v === "") continue;
    if (Array.isArray(v)) v.forEach((x) => url.searchParams.append(k, x));
    else url.searchParams.set(k, String(v));
  }
  return typeof window === "undefined" ? url.toString() : url.pathname + url.search;
}

/**
 * Browser-side API call through the Next BFF (`/api/v1/*`). The session cookie is httpOnly, so no token is handled here.
 * Mutations send an Idempotency-Key so a double click or retry cannot create duplicates.
 */
export async function api<T>(
  method: string,
  path: string,
  options: { body?: unknown; query?: Query; idempotencyKey?: string; signal?: AbortSignal } = {},
): Promise<T> {
  const mutating = method !== "GET";
  const res = await fetch(buildUrl(path, options.query), {
    method,
    headers: {
      accept: "application/json",
      ...(options.body !== undefined ? { "content-type": "application/json" } : {}),
      ...(mutating ? { "idempotency-key": options.idempotencyKey ?? newIdempotencyKey() } : {}),
    },
    body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
    signal: options.signal,
    credentials: "same-origin",
  });

  if (!res.ok) {
    const error = await ApiError.fromResponse(res);
    if (error.isUnauthorized && typeof window !== "undefined" && !window.location.pathname.includes("/login")) {
      window.location.href = `/login?next=${encodeURIComponent(window.location.pathname + window.location.search)}`;
    }
    throw error;
  }
  if (res.status === 204 || res.status === 202) return undefined as T;
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

export const apiGet = <T>(path: string, query?: Query, signal?: AbortSignal) => api<T>("GET", path, { query, signal });
export const apiPost = <T>(path: string, body?: unknown, idempotencyKey?: string) => api<T>("POST", path, { body, idempotencyKey });
export const apiPut = <T>(path: string, body?: unknown) => api<T>("PUT", path, { body });
export const apiDelete = <T = void>(path: string) => api<T>("DELETE", path);
