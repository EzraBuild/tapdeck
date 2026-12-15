import { defineConfig } from 'vitest/config';

// A static page: relative asset paths so it works from any host or straight from disk.
export default defineConfig({
  base: './',
  build: {
    outDir: 'dist',
    emptyOutDir: true,
  },
});
