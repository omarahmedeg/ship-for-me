import { describe, expect, it } from "vitest";
import { CURRENCIES, COUNTRY_CODES, countryName, formatMoney, formatRelative, toNumber } from "./format";

describe("toNumber", () => {
  it("parses API decimals that may arrive as strings", () => {
    expect(toNumber("12.50")).toBe(12.5);
    expect(toNumber(7)).toBe(7);
  });
  it("never returns NaN", () => {
    expect(toNumber(null)).toBe(0);
    expect(toNumber(undefined)).toBe(0);
    expect(toNumber("")).toBe(0);
    expect(toNumber("abc")).toBe(0);
  });
});

describe("formatMoney", () => {
  it("formats per locale and currency", () => {
    expect(formatMoney(1234.5, "USD", "en")).toBe("$1,234.50");
  });
  it("renders a dash for missing amounts and survives unknown currencies", () => {
    expect(formatMoney(null, "USD")).toBe("-");
    expect(formatMoney(5, "NOPE", "en")).toContain("5");
  });
});

describe("formatRelative", () => {
  const now = Date.parse("2026-01-01T12:00:00Z");
  it("picks a sensible unit", () => {
    expect(formatRelative("2026-01-01T12:00:30Z", "en", now)).toBe("in 30 seconds");
    expect(formatRelative("2026-01-01T09:00:00Z", "en", now)).toBe("3 hours ago");
    expect(formatRelative("2026-01-03T12:00:00Z", "en", now)).toBe("in 2 days");
  });
});

describe("country and currency lists", () => {
  it("names countries in the requested locale", () => {
    expect(countryName("eg", "en")).toBe("Egypt");
    expect(countryName("EG", "ar")).toBe("مصر");
  });
  it("has no duplicate countries and keeps Egypt first", () => {
    expect(new Set(COUNTRY_CODES).size).toBe(COUNTRY_CODES.length);
    expect(COUNTRY_CODES[0]).toBe("EG");
  });
  it("matches the backend's supported currencies", () => {
    expect([...CURRENCIES]).toEqual(["USD", "EUR", "GBP", "EGP", "SAR", "AED"]);
  });
});
