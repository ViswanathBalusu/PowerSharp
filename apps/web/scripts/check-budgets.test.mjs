// The budget check counts what the first page loads, and only that (T41.17.03).
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { checkBudgets, findStatic } from './check-budgets.mjs';

// Random letters do not get smaller than three quarters.
const noise = (bytes) => `/*${randomBytes(bytes).toString('base64url')}*/`;
const page = '<link rel="icon" href="./icon.svg"><script type="module" crossorigin src="./assets/index.js"></script><link rel="stylesheet" crossorigin href="./assets/index.css">';

function build(t, files) {
  const dir = mkdtempSync(join(tmpdir(), 'budgets-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  for (const [name, text] of Object.entries({ 'index.html': page, 'assets/index.js': 'console.log(1);', 'assets/index.css': 'p{color:red}', ...files })) {
    mkdirSync(dirname(join(dir, name)), { recursive: true });
    writeFileSync(join(dir, name), text);
  }
  return checkBudgets(dir);
}

test('a small build passes', (t) => {
  const { files, violations } = build(t, {});
  assert.deepEqual(violations, []);
  assert.deepEqual(files.map((file) => file.path), ['index.html', 'assets/index.js', 'assets/index.css']);
});

test('a script over its budget fails, and a style as well', (t) => {
  assert.match(build(t, { 'assets/index.js': noise(151 * 1024) }).violations.join(), /\.js files of the first page/);
  assert.match(build(t, { 'assets/index.css': noise(31 * 1024) }).violations.join(), /\.css files of the first page/);
});

test('a chunk that is imported statically counts, also through another one', (t) => {
  const { files, violations } = build(t, {
    'assets/index.js': 'import{a as e}from"./one.js";e();',
    'assets/one.js': 'const x=1;import"./two.js";export{x as a};',
    'assets/two.js': noise(151 * 1024),
  });
  assert.equal(violations.length, 1);
  assert.ok(files.some((file) => file.path === 'assets/two.js'));
});

test('a chunk that is loaded later does not count', (t) => {
  const { files, violations } = build(t, {
    'assets/index.js': 'const l=()=>import("./renderer.js");const m=()=>import(`./renderer.js`);l(m);',
    'assets/renderer.js': noise(400 * 1024),
  });
  assert.deepEqual(violations, []);
  assert.ok(!files.some((file) => file.path === 'assets/renderer.js'));
});

test('a build that is not there or not whole does not pass', (t) => {
  assert.notDeepEqual(checkBudgets(join(tmpdir(), 'no-such-build')).violations, []);
  assert.match(build(t, { 'assets/index.js': 'import"./gone.js";' }).violations.join(), /gone\.js is needed/);
  assert.match(build(t, { 'assets/index.js': 'import"https://cdn.example.com/x.js";' }).violations.join(), /not in the build/);
});

test('every form of a static import is found', () => {
  const code = 'import e from"./a.js";import*as t from"./b.js";import{c}from"./c.js";export*from"./d.js";export{x}from"./e.js";import n,{m}from"./f.js";import("./later.js");';
  assert.deepEqual(findStatic(code, '.js'), ['./a.js', './b.js', './c.js', './d.js', './e.js', './f.js']);
});
