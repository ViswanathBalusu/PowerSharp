import { defineConfig, devices } from '@playwright/test';

// The end-to-end tests (T41.10.12, T41.10.13). Each worker starts an agent server of its own with the scripted model; the app has to be built before (npm run build).
export default defineConfig({
  testDir: 'tests/e2e',
  fullyParallel: true,
  forbidOnly: process.env['CI'] !== undefined,
  // A test that passes only the second time has a fault, so none is tried again.
  retries: 0,
  workers: process.env['CI'] === undefined ? 3 : 2,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: process.env['CI'] === undefined ? [['list']] : [['list'], ['github'], ['html', { open: 'never' }]],
  use: {
    // A trace would have the key of the server in it.
    trace: 'off',
    screenshot: 'only-on-failure',
    viewport: { width: 1440, height: 900 },
  },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 900 } } },
    { name: 'firefox', use: { ...devices['Desktop Firefox'], viewport: { width: 1440, height: 900 } } },
    { name: 'webkit', use: { ...devices['Desktop Safari'], viewport: { width: 1440, height: 900 } } },
  ],
});
