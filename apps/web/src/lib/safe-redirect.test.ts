import { describe, expect, it } from "vitest";
import { safeNext } from "./safe-redirect";

describe("safeNext", () => {
  it("allows same-site absolute paths, including query strings", () => {
    expect(safeNext("/orders/123?tab=chat")).toBe("/orders/123?tab=chat");
  });

  it.each([
    "//evil.example",
    "/\\evil.example",
    "https://evil.example",
    "javascript:alert(1)",
    "evil.example",
    "/ok\r\nSet-Cookie: x=1",
    "",
  ])("rejects %j", (value) => {
    expect(safeNext(value)).toBe("/dashboard");
  });

  it("uses the supplied fallback and handles null/undefined", () => {
    expect(safeNext(null, "/home")).toBe("/home");
    expect(safeNext(undefined)).toBe("/dashboard");
  });
});
