import { defineConfig } from '@playwright/test'
export default defineConfig({
  testDir: './e2e', testMatch: 'catalog.live.spec.js', workers: 1, retries: 0, timeout: 45_000,
  reporter: './e2e/docker-safe-reporter.js', outputDir: '../artifacts/docker-step23-browser',
  use: { baseURL: 'https://localhost:8443', browserName: 'chromium', headless: true,
    ignoreHTTPSErrors: false, trace: 'off', screenshot: 'off', video: 'off',
    launchOptions: { env: { ...process.env, HOME: process.env.BUILDPRO_DOCKER_BROWSER_HOME } } },
})
