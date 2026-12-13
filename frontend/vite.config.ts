/// <reference types="vitest/config" />
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    proxy: {
      // Mirrors the nginx proxy used in Docker, for `npm run dev`.
      '/api': 'http://localhost:8080',
    },
  },
  test: {
    environment: 'jsdom',
    globals: true,
    // Tests must not depend on the settings in someone's .env.local.
    env: { VITE_GOOGLE_CLIENT_ID: '', VITE_RESUME_ENABLED: '' },
    setupFiles: ['./src/test/setup.ts'],
    // Tests that walk through several screens pass the default 5 s on a busy machine.
    testTimeout: 15000,
  },
})
