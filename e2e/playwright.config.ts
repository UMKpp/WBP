import { defineConfig } from '@playwright/test'
import { fileURLToPath } from 'node:url'

const baseURL = 'http://127.0.0.1:14173'

export default defineConfig({
  testDir: './tests',
  globalSetup: './isolated-api.ts',
  use: { baseURL, browserName: 'chromium' },
  webServer: {
    command: 'node ./node_modules/vite/bin/vite.js --mode e2e --host 127.0.0.1 --port 14173 --strictPort',
    cwd: fileURLToPath(new URL('../frontend/', import.meta.url)),
    url: baseURL,
    env: { VITE_API_URL: 'http://127.0.0.1:17093' },
    reuseExistingServer: false,
  },
})

