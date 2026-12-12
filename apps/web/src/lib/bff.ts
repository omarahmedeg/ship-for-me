import { createBff } from "@shipforme/api-client/server";

export const gatewayUrl = process.env.GATEWAY_URL || "http://localhost:5100";
export const COOKIE_PREFIX = "sfm";

export const bff = createBff({ gatewayUrl, cookiePrefix: COOKIE_PREFIX });

export const serverApiConfig = { gatewayUrl, cookiePrefix: COOKIE_PREFIX, loginPath: "/login" } as const;
