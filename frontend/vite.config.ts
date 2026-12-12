import react from '@vitejs/plugin-react'
import { loadEnv } from 'vite'
import { defineConfig } from 'vitest/config'

export default defineConfig(({ mode }) => {
  const tls = loadEnv(mode, '.', 'WBP_FRONTEND_TLS_')
  const cert = tls.WBP_FRONTEND_TLS_CERT
  const key = tls.WBP_FRONTEND_TLS_KEY

  if (mode !== 'e2e' && Boolean(cert) !== Boolean(key)) {
    throw new Error('Set both WBP_FRONTEND_TLS_CERT and WBP_FRONTEND_TLS_KEY to run Vite over HTTPS.')
  }

  return {
    plugins: [react()],
    server: {
      host: 'localhost',
      port: 5173,
      strictPort: true,
      https: mode !== 'e2e' && cert && key ? { cert, key } : undefined,
    },
    test: {
      environment: 'jsdom',
      setupFiles: ['./src/test/setup.ts'],
    },
  }
})
