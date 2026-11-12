import { defineConfig } from '@playwright/test'
export default defineConfig({
  testDir: './e2e', testIgnore: 'catalog.live.spec.js', globalSetup: './e2e/global-setup.js', fullyParallel: false, workers: 1, retries: 0,
  use: { baseURL: 'https://buildpro.test', browserName: 'chromium', headless: true,
    trace: 'off', screenshot: 'off', video: 'off',
    launchOptions: { executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH || undefined } },
})
