import { defineConfig } from '@playwright/test'
import { fileURLToPath } from 'node:url'

const baseURL = 'http://127.0.0.1:4173'

export default defineConfig({
  testDir: './tests',
  use: { baseURL, browserName: 'chromium' },
  webServer: {
    command: 'node ./node_modules/vite/bin/vite.js --mode e2e --host 127.0.0.1 --port 4173 --strictPort',
    cwd: fileURLToPath(new URL('../frontend/', import.meta.url)),
    url: baseURL,
    reuseExistingServer: !process.env.CI,
  },
})
