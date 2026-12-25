import { svelte } from '@sveltejs/vite-plugin-svelte';
import { defineConfig } from 'vitest/config';

// Static single-page build: no server-side rendering and no Node.js at run time (FR-AGT-400).
// Relative asset URLs let the agent server mount the files under any path. The build writes
// separate script and style files (no inline code), which the Content-Security-Policy of
// spec 41 section 8.2 requires.
export default defineConfig({
  base: './',
  plugins: [svelte()],
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    sourcemap: false,
    target: 'es2022',
    cssCodeSplit: false,
  },
  test: {
    environment: 'node',
    include: ['src/**/*.test.ts'],
    // Without this, a test that reads a style sheet with ?raw gets an empty text.
    css: { include: [/\?raw$/, /\/(?:tokens|theme)\.css/] },
  },
});
