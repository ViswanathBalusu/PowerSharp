import { defineConfig, devices } from '@playwright/test';

// The deck viewer in a scripted host of MCP Apps (T41.12.07, TR-AGT-014). It tests the file that is committed in src/PowerSharp.Mcp, and needs no server and no network: the harness answers every
// request itself.
export default defineConfig({
  testDir: 'tests/viewer',
  fullyParallel: true,
  forbidOnly: process.env['CI'] !== undefined,
  retries: 0,
  workers: process.env['CI'] === undefined ? 3 : 2,
  timeout: 30_000,
  expect: { timeout: 10_000 },
  reporter: process.env['CI'] === undefined ? [['list']] : [['list'], ['github']],
  outputDir: 'test-results/viewer',
  // A picture of a failure puts a style of its own into the page, which the policy of the viewer refuses.
  use: { trace: 'off', screenshot: 'off' },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'] } },
    { name: 'firefox', use: { ...devices['Desktop Firefox'] } },
    { name: 'webkit', use: { ...devices['Desktop Safari'] } },
  ],
});
