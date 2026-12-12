import { expect, type Page } from "@playwright/test";

export const MAILPIT = process.env.MAILPIT_URL ?? "http://localhost:18025";
export const ADMIN_URL = process.env.ADMIN_URL ?? "http://localhost:3101";
export const PASSWORD = "Pw-E2e-Test-12345";

export const uniqueEmail = (label: string) => `pw-${label}+${Date.now()}-${Math.floor(Math.random() * 1e4)}@example.com`;

/** Finds the verification link Mailpit received for this address. */
export async function verificationLink(email: string): Promise<string> {
  for (let i = 0; i < 30; i++) {
    const list = await (await fetch(`${MAILPIT}/api/v1/messages?limit=200`)).json();
    const msg = list.messages?.find((m: { Subject: string; To: { Address: string }[] }) => m.Subject === "Confirm your email" && m.To?.some((t) => t.Address === email));
    if (msg) {
      const full = await (await fetch(`${MAILPIT}/api/v1/message/${msg.ID}`)).json();
      const match = (full.Text + full.HTML).match(/https?:\/\/[^\s"'<>]*verify-email\?[^\s"'<>]+/);
      // Emails link to the configured public URL; return a path so tests work against any base URL.
      if (match) { const u = new URL(match[0].replace(/&amp;/g, "&")); return u.pathname + u.search; }
    }
    await new Promise((r) => setTimeout(r, 1000));
  }
  throw new Error(`no verification email for ${email}`);
}

export async function register(page: Page, email: string, name = "Playwright Tester") {
  await page.goto("/register");
  await page.getByLabel("Full name").fill(name);
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password").fill(PASSWORD);
  await page.getByRole("checkbox").check();
  await page.getByRole("button", { name: "Create account" }).click();
}

export async function login(page: Page, email: string) {
  await page.goto("/login");
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password").fill(PASSWORD);
  await page.getByRole("button", { name: "Log in" }).click();
  await expect(page).toHaveURL(/dashboard/);
}
