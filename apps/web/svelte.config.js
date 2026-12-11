// Svelte compiler settings. SvelteKit is not used (FR-AGT-400); this file is read by
// @sveltejs/vite-plugin-svelte, svelte-check and eslint-plugin-svelte.
import { vitePreprocess } from '@sveltejs/vite-plugin-svelte';

export default {
  preprocess: vitePreprocess(),
  compilerOptions: {
    runes: true,
  },
};
