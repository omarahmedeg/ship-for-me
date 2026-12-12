import { describe, expect, it } from "vitest";
import { ApiError } from "./errors";
import { decodeJwt, isFresh, rolesOf } from "./server/jwt";

const token = (claims: object) =>
  `x.${Buffer.from(JSON.stringify(claims)).toString("base64url")}.y`;

describe("jwt helpers", () => {
  it("decodes claims without verifying", () => {
    const claims = decodeJwt(token({ sub: "u1", exp: 123, role: "admin" }));
    expect(claims?.sub).toBe("u1");
    expect(rolesOf(claims)).toEqual(["admin"]);
  });

  it("handles single, multiple and missing roles", () => {
    expect(rolesOf({ sub: "u", exp: 1, role: ["admin", "support"] })).toEqual(["admin", "support"]);
    expect(rolesOf({ sub: "u", exp: 1 })).toEqual([]);
    expect(rolesOf(null)).toEqual([]);
  });

  it("returns null for garbage", () => {
    expect(decodeJwt("not-a-token")).toBeNull();
    expect(decodeJwt("a.%%%.c")).toBeNull();
    expect(decodeJwt(undefined)).toBeNull();
  });

  it("treats tokens about to expire as stale", () => {
    const now = Math.floor(Date.now() / 1000);
    expect(isFresh(token({ sub: "u", exp: now + 600 }))).toBe(true);
    expect(isFresh(token({ sub: "u", exp: now + 5 }))).toBe(false);
    expect(isFresh(token({ sub: "u", exp: now - 5 }))).toBe(false);
    expect(isFresh(null)).toBe(false);
  });
});

describe("ApiError.fromResponse", () => {
  it("reads RFC 7807 problem details", async () => {
    const res = new Response(JSON.stringify({ title: "Upload the purchase receipt as proof.", code: "receipt_required", traceId: "t1" }), { status: 400 });
    const err = await ApiError.fromResponse(res);
    expect(err.status).toBe(400);
    expect(err.code).toBe("receipt_required");
    expect(err.message).toBe("Upload the purchase receipt as proof.");
    expect(err.traceId).toBe("t1");
  });

  it("falls back to a code derived from the status when the body is not JSON", async () => {
    const err = await ApiError.fromResponse(new Response("<html>bad gateway</html>", { status: 502 }));
    expect(err.code).toBe("server_error");
    expect((await ApiError.fromResponse(new Response("", { status: 429 }))).isRateLimited).toBe(true);
    expect((await ApiError.fromResponse(new Response("", { status: 401 }))).isUnauthorized).toBe(true);
  });
});
