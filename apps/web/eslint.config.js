import js from '@eslint/js';
import svelte from 'eslint-plugin-svelte';
import { defineConfig } from 'eslint/config';
import ts from 'typescript-eslint';
import svelteConfig from './svelte.config.js';

export default defineConfig(
  { ignores: ['dist/', 'node_modules/', 'policy/fixtures/'] },
  js.configs.recommended,
  ts.configs.recommended,
  svelte.configs.recommended,
  {
    files: ['**/*.svelte', '**/*.svelte.ts'],
    languageOptions: {
      parserOptions: {
        projectService: true,
        extraFileExtensions: ['.svelte'],
        parser: ts.parser,
        svelteConfig,
      },
    },
  },
  {
    // Node.js scripts of the policy checks (T41.09.02); they never ship.
    files: ['scripts/**/*.mjs'],
    languageOptions: { globals: { console: 'readonly', process: 'readonly', structuredClone: 'readonly' } },
  },
  {
    files: ['**/*.svelte'],
    rules: {
      // The type check reports undefined names; the core rule does not know browser globals.
      'no-undef': 'off',
      // The Markdown renderer must build DOM nodes only (FR-AGT-412).
      'svelte/no-at-html-tags': 'error',
    },
  },
);
