import "server-only";
import { cookies } from "next/headers";
import { cache } from "react";
import { decodeJwt, rolesOf } from "@shipforme/api-client/server";
import type { User } from "@shipforme/api-client";
import { COOKIE_PREFIX, gatewayUrl } from "./bff";

export const getStaff = cache(async (): Promise<User | null> => {
  const token = (await cookies()).get(`${COOKIE_PREFIX}_at`)?.value;
  if (!token) return null;
  try {
    const res = await fetch(`${gatewayUrl}/api/v1/account/me`, { headers: { authorization: `Bearer ${token}` }, cache: "no-store" });
    return res.ok ? ((await res.json()) as User) : null;
  } catch {
    return null;
  }
});

/** Roles come from the token; the API enforces them again on every call, so this only decides what the UI shows. */
export async function currentRoles(): Promise<string[]> {
  const token = (await cookies()).get(`${COOKIE_PREFIX}_at`)?.value;
  return rolesOf(decodeJwt(token));
}
