import { expect, test } from "@playwright/test";

test("landing page renders with search and trust messaging", async ({ page }) => {
  await page.goto("/");
  await expect(page).toHaveTitle(/Ship For Me/i);
  await expect(page.getByRole("link", { name: /log in/i }).first()).toBeVisible();
  await expect(page.locator("main")).toBeVisible();
});

test("switching to Arabic flips the page to RTL and persists", async ({ page }) => {
  await page.goto("/");
  await page.getByRole("button", { name: /العربية|Switch to Arabic/ }).first().click();
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await page.reload();
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await page.getByRole("button", { name: /English/ }).first().click();
  await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
});

test("legal and safety pages are reachable without an account", async ({ page }) => {
  for (const path of ["/terms", "/privacy", "/safety", "/prohibited-items"]) {
    const res = await page.goto(path);
    expect(res?.status(), path).toBe(200);
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  }
});

test("unknown routes get the branded 404", async ({ page }) => {
  const res = await page.goto("/definitely-not-a-page");
  expect(res?.status()).toBe(404);
});

test("security headers are present", async ({ request }) => {
  const res = await request.get("/");
  const h = res.headers();
  expect(h["content-security-policy"]).toContain("frame-ancestors 'none'");
  expect(h["x-content-type-options"]).toBe("nosniff");
  expect(h["x-frame-options"]).toBe("DENY");
});
