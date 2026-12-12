import "server-only";
import { cookies } from "next/headers";
import { cache } from "react";
import type { User } from "@shipforme/api-client";
import { COOKIE_PREFIX, gatewayUrl } from "./bff";

/** The signed-in user for this request, or null. Never redirects, so public pages can personalise themselves. */
export const getCurrentUser = cache(async (): Promise<User | null> => {
  const token = (await cookies()).get(`${COOKIE_PREFIX}_at`)?.value;
  if (!token) return null;
  try {
    const res = await fetch(`${gatewayUrl}/api/v1/account/me`, { headers: { authorization: `Bearer ${token}` }, cache: "no-store" });
    return res.ok ? ((await res.json()) as User) : null;
  } catch {
    return null;
  }
});
