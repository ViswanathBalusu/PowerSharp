// The rules that keep text from becoming HTML find what they are for (T41.10.07).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { ESLint } from 'eslint';

const eslint = new ESLint({
  cwd: fileURLToPath(new URL('..', import.meta.url)),
  // The examples are no files of the project, and these rules need no types.
  overrideConfig: { languageOptions: { parserOptions: { projectService: false } } },
});

async function rulesFor(code, filePath) {
  const [result] = await eslint.lintText(code, { filePath });
  return result.messages.map((message) => message.ruleId);
}

const component = (markup) => `<script lang="ts">\n  let { text }: { text: string } = $props();\n</script>\n\n${markup}\n`;

test('a component may not insert HTML', async () => {
  assert.deepEqual(await rulesFor(component('<p>{text}</p>'), 'src/Example.svelte'), []);
  assert.deepEqual(await rulesFor(component('{@html text}'), 'src/Example.svelte'), ['svelte/no-at-html-tags']);
  assert.deepEqual(await rulesFor(component('<div contenteditable="true" bind:innerHTML={text}></div>'), 'src/Example.svelte'), ['no-restricted-syntax']);
  assert.deepEqual(await rulesFor(component('<iframe title="x" srcdoc={text}></iframe>'), 'src/Example.svelte'), ['no-restricted-syntax']);
});

const statements = [
  'element.innerHTML = text;',
  "element['innerHTML'] = text;",
  'element.outerHTML = text;',
  "element.insertAdjacentHTML('beforeend', text);",
  'element.setHTMLUnsafe(text);',
  'document.write(text);',
  'range.createContextualFragment(text);',
  "new DOMParser().parseFromString(text, 'text/html');",
];

for (const statement of statements) {
  test(`a module may not have ${statement}`, async () => {
    const code = `export function show(element: HTMLElement, range: Range, text: string) {\n  void [element, range, text];\n  ${statement}\n}\n`;
    assert.deepEqual(await rulesFor(code, 'src/example.ts'), ['no-restricted-properties']);
  });
}
