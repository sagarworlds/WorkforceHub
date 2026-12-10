import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './e2e',
  timeout: 120_000,
  expect: {
    timeout: 15_000,
  },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: 'list',
  use: {
    baseURL: 'http://localhost:4201',
    channel: process.env.CI ? undefined : 'chrome',
    headless: true,
    trace: 'on-first-retry',
  },
  webServer: [
    {
      command: 'node e2e/start-backend.mjs',
      url: 'http://localhost:5299/swagger/index.html',
      reuseExistingServer: false,
      timeout: 180_000,
    },
    {
      command: 'npx ng serve --configuration e2e --port 4201',
      url: 'http://localhost:4201',
      reuseExistingServer: false,
      timeout: 180_000,
    },
  ],
});
