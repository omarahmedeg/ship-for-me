import { expect, test } from "@playwright/test";

test("mobile: no horizontal overflow on public pages", async ({ page }) => {
  for (const path of ["/", "/trips", "/requests", "/login", "/register", "/terms"]) {
    await page.goto(path);
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(overflow, `${path} overflows by ${overflow}px`).toBeLessThanOrEqual(1);
  }
});
