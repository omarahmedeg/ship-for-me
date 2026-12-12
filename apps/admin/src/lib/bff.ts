import { createBff } from "@shipforme/api-client/server";

export const gatewayUrl = process.env.GATEWAY_URL || "http://localhost:5100";
/** Separate cookie prefix: a staff member can be signed in to the console and the public site as two different people. */
export const COOKIE_PREFIX = "sfm_admin";
export const STAFF_ROLES = ["admin", "support", "moderator"];

export const bff = createBff({ gatewayUrl, cookiePrefix: COOKIE_PREFIX, requireRoles: STAFF_ROLES });

export const serverApiConfig = { gatewayUrl, cookiePrefix: COOKIE_PREFIX, loginPath: "/login" } as const;
