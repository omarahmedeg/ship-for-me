import "server-only";
import { serverFetch } from "@shipforme/api-client/server";
import { serverApiConfig } from "./bff";

type Query = Record<string, string | number | boolean | undefined | null>;

export const sGet = <T>(path: string, query?: Query) => serverFetch<T>(serverApiConfig, path, { query });
export const sGetOrNull = <T>(path: string, query?: Query) => serverFetch<T | null>(serverApiConfig, path, { query, allow404: true });

/** Like sGetOrNull but also swallows server errors, so one failing widget doesn't take the whole page down. */
export async function sTry<T>(path: string, query?: Query): Promise<T | null> {
  try {
    return await serverFetch<T | null>(serverApiConfig, path, { query, allow404: true });
  } catch (e) {
    if (e && typeof e === "object" && "digest" in e && String((e as { digest?: string }).digest).startsWith("NEXT_REDIRECT")) throw e;
    return null;
  }
}
