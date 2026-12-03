import { defineConfig } from '@playwright/test'

// Same isolated topology as the Material Catalog live suite (playwright.live.config.js):
// Vite preview on https://localhost:55519 with the disposable CA, proxying to the real API.
export default defineConfig({
  testDir: './e2e',
  testMatch: 'material-requests.live.spec.js',
  globalSetup: './e2e/live-global-setup.js',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  timeout: 60_000,
  use: {
    baseURL: 'https://localhost:55519',
    browserName: 'chromium',
    headless: true,
    ignoreHTTPSErrors: false,
    trace: 'off',
    screenshot: 'off',
    video: 'off',
  },
})
