import { defineConfig } from '@playwright/test';

// Uses the Microsoft Edge that ships with Windows (and the GitHub Windows runners), so no
// browser download is needed. Tapdeck itself only runs on Windows.
export default defineConfig({
  testDir: './tests',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    channel: 'msedge',
    trace: 'retain-on-failure',
  },
});
