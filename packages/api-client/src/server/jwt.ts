export interface JwtClaims {
  sub: string;
  exp: number;
  jti?: string;
  role?: string | string[];
  email?: string;
  /** "1" when the user has two-factor authentication enabled. */
  tfa?: string;
}

/** Reads the claims without verifying the signature. The gateway verifies; this is only used for expiry and routing UI. */
export function decodeJwt(token: string | undefined | null): JwtClaims | null {
  if (!token) return null;
  const part = token.split(".")[1];
  if (!part) return null;
  try {
    const json = Buffer.from(part.replace(/-/g, "+").replace(/_/g, "/"), "base64").toString("utf8");
    return JSON.parse(json) as JwtClaims;
  } catch {
    return null;
  }
}

export function rolesOf(claims: JwtClaims | null): string[] {
  if (!claims?.role) return [];
  return Array.isArray(claims.role) ? claims.role : [claims.role];
}

/** True when the token is valid for at least `skewSeconds` more seconds. */
export function isFresh(token: string | undefined | null, skewSeconds = 20): boolean {
  const claims = decodeJwt(token);
  return !!claims && claims.exp * 1000 - Date.now() > skewSeconds * 1000;
}
