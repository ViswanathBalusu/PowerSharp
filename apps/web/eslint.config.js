import js from '@eslint/js';
import svelte from 'eslint-plugin-svelte';
import { defineConfig } from 'eslint/config';
import ts from 'typescript-eslint';
import svelteConfig from './svelte.config.js';

export default defineConfig(
  { ignores: ['dist/', 'dist-viewer/', 'node_modules/', 'policy/fixtures/', 'playwright-report/', 'test-results/'] },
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
    rules: {
      '@typescript-eslint/no-unused-vars': ['error', { argsIgnorePattern: '^_', varsIgnorePattern: '^_' }],
      // Text of decks, models and other people never becomes HTML (FR-AGT-412). scripts/lint-rules.test.mjs has an example of each.
      'no-restricted-properties': [
        'error',
        ...['innerHTML', 'outerHTML', 'srcdoc', 'insertAdjacentHTML', 'setHTMLUnsafe', 'parseHTMLUnsafe', 'createContextualFragment', 'parseFromString'].map((property) => ({
          property,
          message: 'Build elements and text nodes instead.',
        })),
        { object: 'document', property: 'write', message: 'Build elements and text nodes instead.' },
      ],
      'no-restricted-syntax': [
        'error',
        // An assignment and a binding in a template name the property in another way.
        { selector: 'SvelteAttribute[key.name=/^(innerHTML|outerHTML|srcdoc)$/i]', message: 'Use text instead.' },
        { selector: 'SvelteDirective[key.name.name=/^(innerHTML|outerHTML)$/i]', message: 'Use text instead.' },
      ],
      'no-eval': 'error',
      'no-implied-eval': 'error',
      'no-new-func': 'error',
    },
  },
  {
    // Node.js scripts of the policy checks (T41.09.02); they never ship.
    files: ['scripts/**/*.mjs'],
    languageOptions: { globals: { Buffer: 'readonly', console: 'readonly', process: 'readonly', URL: 'readonly', structuredClone: 'readonly' } },
  },
  {
    files: ['**/*.svelte'],
    rules: {
      // The type check reports undefined names; the core rule does not know browser globals.
      'no-undef': 'off',
      'svelte/no-at-html-tags': 'error',
    },
  },
);
