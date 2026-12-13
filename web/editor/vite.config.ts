import { svelte } from '@sveltejs/vite-plugin-svelte';
import { defineConfig } from 'vitest/config';

// The editor runs in WebView2 (current Chromium), so it can target modern JavaScript.
export default defineConfig({
  plugins: [svelte()],
  base: '/editor/',
  build: {
    target: 'es2022',
    outDir: 'dist',
    emptyOutDir: true,
  },
  test: {
    environment: 'jsdom',
  },
});
