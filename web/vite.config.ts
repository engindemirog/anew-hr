import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    // The WebAPI's development port (src/AnewHr.WebAPI/Properties/launchSettings.json).
    proxy: { '/api': 'http://localhost:5080' },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    // resource hygiene: single run, no watch, no lingering worker pool
    watch: false,
    pool: 'threads',
    restoreMocks: true,
  },
});
