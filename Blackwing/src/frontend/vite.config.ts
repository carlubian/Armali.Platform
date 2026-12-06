/// <reference types="vitest/config" />
import { fileURLToPath, URL } from 'node:url'

import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

/**
 * Backend origin the development server proxies `/api` to.
 *
 * The browser always requests relative `/api/...` URLs so the session and
 * antiforgery cookies stay same-origin; Vite proxies them in development and
 * Caddy routes the same path in the container stack. Defaults to the backend
 * HTTP launch profile.
 */
function resolveProxyTarget(): string {
  const fallback = 'http://localhost:5104'
  const override = process.env.BLACKWING_FRONTEND_PROXY_TARGET
  if (override === undefined || override === '') return fallback

  const parsed = new URL(override)
  if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
    throw new Error(
      `BLACKWING_FRONTEND_PROXY_TARGET must use http or https, received: ${override}`,
    )
  }
  return parsed.origin
}

export default defineConfig({
  plugins: [react()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    port: 5174,
    strictPort: true,
    proxy: {
      '/api': { target: resolveProxyTarget(), changeOrigin: false },
    },
  },
  test: {
    globals: true,
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    css: false,
    include: ['src/**/*.test.{ts,tsx}'],
    env: {
      VITE_API_BASE_URL: '/api',
      VITE_APP_VERSION: 'test',
    },
    coverage: {
      provider: 'v8',
      reportsDirectory: './coverage',
      include: ['src/**/*.{ts,tsx}'],
      exclude: ['src/**/*.test.{ts,tsx}', 'src/test/**', 'src/vite-env.d.ts'],
    },
  },
})
