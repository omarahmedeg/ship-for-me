import { expect, test } from "@playwright/test";
import { ADMIN_URL, PASSWORD, register, uniqueEmail, verificationLink } from "./helpers";

const adminEmail = process.env.ADMIN_EMAIL ?? "admin@shipforme.local";
const adminPassword = process.env.ADMIN_PASSWORD ?? "Admin#12345!";

test("staff can sign in to the console and see the queues", async ({ page }) => {
  await page.goto(`${ADMIN_URL}/`);
  await expect(page).toHaveURL(/\/login/);
  await page.getByLabel("Email").fill(adminEmail);
  await page.getByLabel("Password").fill(adminPassword);
  await page.getByRole("button", { name: /sign in|log in/i }).click();
  await expect(page).not.toHaveURL(/\/login/);
  for (const path of ["/kyc", "/orders", "/disputes", "/payouts", "/fraud"]) {
    const res = await page.goto(`${ADMIN_URL}${path}`);
    expect(res?.status(), path).toBe(200);
  }
});

test("a regular member is refused by the console", async ({ page, browser }) => {
  const email = uniqueEmail("member");
  await register(page, email);
  await page.goto(await verificationLink(email));

  const ctx = await browser.newContext();
  const admin = await ctx.newPage();
  await admin.goto(`${ADMIN_URL}/login`);
  await admin.getByLabel("Email").fill(email);
  await admin.getByLabel("Password").fill(PASSWORD);
  await admin.getByRole("button", { name: /sign in|log in/i }).click();
  await expect(admin).toHaveURL(/\/login/);
  await expect(admin.getByRole("alert").first()).toBeVisible();
  await ctx.close();
});
