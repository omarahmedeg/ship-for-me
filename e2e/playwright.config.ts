import { defineConfig, devices } from "@playwright/test";

/**
 * Browser tests against a running stack (docker compose + `pnpm --filter @shipforme/web start`, admin on :3101).
 *   WEB_URL=http://localhost:3100 ADMIN_URL=http://localhost:3101 MAILPIT_URL=http://localhost:18025 pnpm e2e
 */
export default defineConfig({
  testDir: "./tests",
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["github"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL: process.env.WEB_URL ?? "http://localhost:3100",
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
  },
  projects: [
    { name: "desktop", use: { ...devices["Desktop Chrome"] } },
    { name: "mobile", use: { ...devices["Pixel 7"] }, testMatch: /responsive\.spec\.ts/ },
  ],
});
