import { describe, expect, it } from "vitest";
import { isPhone, normalizePhone } from "./phone";

describe("phone numbers", () => {
  it.each([
    ["+20 100 000 0000", "+201000000000"],
    ["+1 (416) 555-0100", "+14165550100"],
    ["0020 100 000 0000", "+201000000000"],
  ])("accepts %s", (typed, sent) => {
    expect(isPhone(typed)).toBe(true);
    expect(normalizePhone(typed)).toBe(sent);
  });

  it.each(["01000000000", "+0123456789", "+20 abc", "+123"])("rejects %s", (typed) => expect(isPhone(typed)).toBe(false));
});
