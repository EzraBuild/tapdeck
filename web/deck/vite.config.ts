import { defineConfig } from 'vitest/config';

// The deck must run on iOS 15 Safari and Android 9 Chrome, so keep the output conservative.
export default defineConfig({
  build: {
    target: ['es2020', 'safari15', 'chrome87'],
    outDir: 'dist',
    emptyOutDir: true,
  },
  test: {
    environment: 'jsdom',
  },
});
