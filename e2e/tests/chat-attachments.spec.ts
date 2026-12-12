import { readFileSync } from "node:fs";
import { expect, test } from "@playwright/test";

/**
 * Needs a conversation, which `scripts/e2e-flow.mjs` creates. Run it with WRITE_USERS=artifacts/e2e-users.json first,
 * then: CHAT_USERS=artifacts/e2e-users.json pnpm e2e
 */
const usersFile = process.env.CHAT_USERS;

test.skip(!usersFile, "set CHAT_USERS to the file written by e2e-flow (WRITE_USERS)");

const PNG = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==", "base64");

test("requester sends a photo in chat and the traveler sees it", async ({ page, browser }) => {
  const users = JSON.parse(readFileSync(usersFile!, "utf8")) as { requester: string; traveler: string; password: string };

  async function signIn(p: typeof page, email: string) {
    await p.goto("/login");
    await p.getByLabel("Email").fill(email);
    await p.getByLabel("Password").fill(users.password);
    await p.getByRole("button", { name: "Log in" }).click();
    await expect(p).toHaveURL(/dashboard/);
  }

  await signIn(page, users.requester);
  await page.goto("/messages");
  await page.getByRole("button", { name: /E2E t\./ }).first().click();

  await page.locator('input[type="file"]').setInputFiles({ name: "photo.png", mimeType: "image/png", buffer: PNG });
  await expect(page.getByText("photo.png")).toBeVisible({ timeout: 20_000 });
  await page.getByRole("textbox", { name: "Write a message" }).fill("photo for you");
  await page.getByRole("button", { name: "Send" }).click();
  await expect(page.locator('[role="log"] img[alt="photo.png"]')).toBeVisible({ timeout: 20_000 });

  // The other person can open it too (the file was shared with them).
  const ctx = await browser.newContext();
  const other = await ctx.newPage();
  await other.goto(new URL("/login", page.url()).toString());
  await other.getByLabel("Email").fill(users.traveler);
  await other.getByLabel("Password").fill(users.password);
  await other.getByRole("button", { name: "Log in" }).click();
  await expect(other).toHaveURL(/dashboard/);
  await other.goto(new URL("/messages", page.url()).toString());
  await other.getByRole("button", { name: /E2E r\./ }).first().click();
  await expect(other.locator('[role="log"] img[alt="photo.png"]')).toBeVisible({ timeout: 20_000 });
  await ctx.close();
});
