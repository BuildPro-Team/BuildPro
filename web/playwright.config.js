import { defineConfig } from '@playwright/test'
export default defineConfig({
  testDir: './e2e', fullyParallel: false, workers: 1, retries: 0,
  use: { baseURL: 'https://buildpro.test', browserName: 'chromium', headless: true,
    trace: 'off', screenshot: 'off', video: 'off',
    launchOptions: { executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH || undefined } },
  webServer: { command: 'npm run preview -- --host 127.0.0.1 --port 5181', url: 'http://127.0.0.1:5181', reuseExistingServer: false },
})
