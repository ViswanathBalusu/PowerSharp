import { defineConfig, devices } from '@playwright/test';

// How fast the built app answers a person (T41.17.03, NFR-AGT-008). The tests measure time, so they run one after the other, in the engine that reports the largest paint. They are part of the
// nightly run and not of each change.
export default defineConfig({
  testDir: 'tests/perf',
  fullyParallel: false,
  forbidOnly: process.env['CI'] !== undefined,
  retries: 0,
  workers: 1,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: [['list']],
  use: { trace: 'off', screenshot: 'off' },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 900 } } }],
});
