import { defineConfig } from '@playwright/test'

export default defineConfig({
  testDir: './tests-live',
  use: { baseURL: 'https://localhost:5173', browserName: 'chromium' },
})
