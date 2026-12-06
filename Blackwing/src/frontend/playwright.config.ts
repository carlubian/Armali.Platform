import { defineConfig, devices } from '@playwright/test'

/**
 * Full-stack end-to-end configuration.
 *
 * Specs live in `tests/frontend/e2e/` and run against a running stack (by
 * default the local Compose stack on port 5526; override with
 * `BLACKWING_E2E_BASE_URL`). Specs that need an account read seeded credentials
 * from the environment and skip themselves without them.
 */
export default defineConfig({
  testDir: '../../tests/frontend/e2e',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 2 : 0,
  reporter: process.env.CI ? 'github' : 'list',
  use: {
    baseURL: process.env.BLACKWING_E2E_BASE_URL ?? 'http://localhost:5526',
    trace: 'on-first-retry',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
})
