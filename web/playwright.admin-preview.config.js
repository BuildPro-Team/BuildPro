import { defineConfig } from '@playwright/test'

// Dev-only Admin Design Preview tests. The preview is served by the Vite dev server on loopback only; it is not part
// of the production build and is never tested through the main application configuration.
export default defineConfig({
  testDir: './e2e-preview', fullyParallel: false, workers: 1, retries: 0,
  use: { baseURL: 'http://127.0.0.1:5196', browserName: 'chromium', headless: true, trace: 'off', screenshot: 'off', video: 'off',
    launchOptions: { executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH || undefined } },
  webServer: { command: 'npx --no-install vite --host 127.0.0.1 --port 5196 --strictPort', url: 'http://127.0.0.1:5196/admin-preview.html',
    reuseExistingServer: false, timeout: 60_000 },
})
