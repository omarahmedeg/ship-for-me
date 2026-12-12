import { expect, test } from "@playwright/test";
import { PASSWORD, login, register, uniqueEmail, verificationLink } from "./helpers";

test("sign up signs you in; verify email; log out; log back in", async ({ page }) => {
  const email = uniqueEmail("auth");
  await register(page, email);
  await expect(page).toHaveURL(/dashboard/);
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Welcome back");

  await page.goto(await verificationLink(email));
  await expect(page.getByText(/verified|you can now/i).first()).toBeVisible();

  // Session cookies are httpOnly: page JavaScript must never see a token.
  expect(await page.evaluate(() => document.cookie)).not.toMatch(/sfm_at|sfm_rt/);

  await page.goto("/dashboard");
  await page.getByRole("button", { name: "Account" }).click();
  await page.getByRole("menuitem", { name: "Log out" }).click();
  await page.goto("/dashboard");
  await expect(page).toHaveURL(/login/);

  await login(page, email);
});

test("wrong password shows an error and stays on the login page", async ({ page }) => {
  await page.goto("/login");
  await page.getByLabel("Email").fill("nobody@example.com");
  await page.getByLabel("Password").fill(PASSWORD + "x");
  await page.getByRole("button", { name: "Log in" }).click();
  await expect(page).toHaveURL(/login/);
  await expect(page.getByRole("alert").first()).toBeVisible();
});

test("protected pages redirect anonymous visitors to login with a return path", async ({ page }) => {
  await page.goto("/orders");
  await expect(page).toHaveURL(/login\?next=%2Forders/);
});

test("a hostile next= parameter never leaves the site", async ({ page }) => {
  const email = uniqueEmail("redirect");
  await register(page, email);
  await page.context().clearCookies();
  await page.goto("/login?next=//evil.example");
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password").fill(PASSWORD);
  await page.getByRole("button", { name: "Log in" }).click();
  await expect(page).toHaveURL(/localhost:\d+\/dashboard/);
});
