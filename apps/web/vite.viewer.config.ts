import { svelte } from '@sveltejs/vite-plugin-svelte';
import { defineConfig } from 'vite';

// The deck viewer of MCP Apps (T41.12.01, FR-AGT-330). It is an entry of its own beside the web app, and its build is one script and one style sheet. scripts/build-viewer.mjs runs this build and
// puts both into one HTML file.
export default defineConfig({
  plugins: [svelte()],
  publicDir: false,
  build: {
    write: false,
    sourcemap: false,
    target: 'es2022',
    cssCodeSplit: false,
    modulePreload: false,
    assetsInlineLimit: Number.MAX_SAFE_INTEGER,
    rolldownOptions: {
      input: 'src/viewer/main.ts',
      output: { codeSplitting: false },
    },
  },
});
