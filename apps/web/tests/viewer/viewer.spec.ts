import { AxeBuilder } from '@axe-core/playwright';
import type { Locator } from '@playwright/test';
import { DECK, expect, test, VIEWER, type Host } from './harness/host.ts';

const canvas = (host: Host) => host.frame.getByTestId('canvas');
const strip = (host: Host) => host.frame.getByRole('navigation', { name: 'Slides' });

/** Waits for the large picture of a slide, with its map of the elements. */
const shows = (host: Host, slide: string) => expect(canvas(host)).toHaveAttribute('data-map', slide);

/** Clicks at a place on the slide, given as parts of its width and height. */
async function clickAt(slide: Locator, x: number, y: number, modifiers: 'Shift'[] = []): Promise<void> {
  const box = (await slide.boundingBox())!;
  await slide.click({ position: { x: x * box.width, y: y * box.height }, modifiers });
}

test('says hello, waits for the tool, and then shows the deck', async ({ host }) => {
  await host.open();
  await expect(host.frame.getByRole('status').first()).toHaveText(/Waiting for the tool/);
  await host.notify('ui/notifications/tool-input', { arguments: { deck: DECK } });
  await host.page.waitForTimeout(300);
  expect(host.methods()).toEqual(['ui/initialize', 'ui/notifications/initialized']);
  expect(host.sent[0]!.params).toMatchObject({ protocolVersion: '2026-01-26', appCapabilities: { availableDisplayModes: ['inline', 'fullscreen'] } });

  await host.finish({ isDryRun: false, versionAfter: 5, operations: [{ op: 'setText', status: 'applied', created: [], changed: ['slide:258/shape:2'], deleted: [] }] });
  await shows(host, 'slide:258');
  await expect(canvas(host).getByRole('img', { name: 'Slide 3: Topic 3' })).toBeVisible();
  await expect(host.frame.getByText('1 changed')).toBeVisible();
  await expect(host.frame.getByText('The text is larger than its box.')).toBeVisible();
  await expect(strip(host).locator('[aria-current="true"]')).toContainText('Topic 3');
});

test('shows that the tool was cancelled or refused', async ({ host }) => {
  await host.open();
  await host.notify('ui/notifications/tool-cancelled', { reason: 'The person stopped it.' });
  await expect(host.frame.getByText('The tool was cancelled.')).toBeVisible();
  await host.notify('ui/notifications/tool-result', { isError: true, content: [{ type: 'text', text: '{"error":{"code":"PSA4010","message":"<b>x</b>"}}' }] });
  await expect(host.frame.getByText('The tool did not do what it was asked.')).toBeVisible();
  await expect(host.frame.getByText('PSA4010')).toBeVisible();
});

test('only reads, and asks for no more slides than are in sight', async ({ host }) => {
  host.slides = Array.from({ length: 500 }, (_, i) => ({ ref: `slide:${256 + i}`, index: i, number: i + 1, title: `Topic ${i + 1}`, hidden: false }));
  await host.open();
  await host.finish();
  await shows(host, 'slide:257');
  await expect(strip(host).locator('img').first()).toBeVisible();
  const calls = host.of('tools/call');
  expect(new Set(calls.map((call) => call['name']))).toEqual(new Set(['render_slide', 'lint_presentation']));
  expect(calls.length).toBeLessThan(30);
  for (const call of calls) if (call['name'] === 'render_slide') expect(call['arguments']).toMatchObject({ deck: DECK, marks: false });
  expect(await strip(host).getByRole('listitem').count()).toBeLessThan(30);

  // The end of a long deck is one key away.
  await strip(host).locator('[aria-current="true"]').focus();
  await host.page.keyboard.press('End');
  await shows(host, 'slide:755');
  await expect(strip(host).getByRole('button', { name: /Topic 500/ })).toBeFocused();
  await expect(strip(host).getByRole('button', { name: /Topic 500/ })).toBeInViewport();
});

test('tells what a person selected, and takes it back', async ({ host }) => {
  await host.open();
  await host.finish();
  await shows(host, 'slide:257');
  await host.page.waitForTimeout(300);
  expect(host.of('ui/update-model-context')).toEqual([]);

  await clickAt(canvas(host), 0.2, 0.6);
  await host.received('ui/update-model-context');
  expect(host.of('ui/update-model-context')).toEqual([
    { structuredContent: { deck: DECK, slide: 'slide:257', elements: ['slide:257/shape:3'] }, content: [{ type: 'text', text: `The person selected these elements on slide:257 of ${DECK} in the deck viewer: slide:257/shape:3.` }] },
  ]);
  await clickAt(canvas(host), 0.7, 0.6, ['Shift']);
  await host.received('ui/update-model-context', 2);
  expect(host.of('ui/update-model-context')[1]).toMatchObject({ structuredContent: { elements: ['slide:257/shape:3', 'slide:257/shape:4'] } });
  await expect(host.frame.getByText('Selected: Slide 2: Topic 2, 2 elements')).toBeVisible();
  await host.frame.getByRole('button', { name: 'Clear the selection' }).click();
  await host.received('ui/update-model-context', 3);
  expect(host.of('ui/update-model-context')[2]).toEqual({ content: [], structuredContent: {} });
  expect(host.methods()).not.toContain('ui/message');
});

test('can be used with the keyboard alone', async ({ host }) => {
  await host.open();
  await host.finish();
  await shows(host, 'slide:257');
  const summary = host.frame.getByText('Elements (3)');
  await summary.focus();
  await host.page.keyboard.press('Enter');
  const table = host.frame.getByRole('list', { name: 'Elements of the slide' }).getByRole('button', { name: 'Table' });
  await table.focus();
  await host.page.keyboard.press('Space');
  await expect(table).toHaveAttribute('aria-pressed', 'true');
  await host.received('ui/update-model-context');
  await host.page.keyboard.press('PageDown');
  await shows(host, 'slide:258');
  await host.received('ui/update-model-context', 2);
  expect(host.of('ui/update-model-context').at(-1)).toMatchObject({ structuredContent: { slide: 'slide:258', elements: [] } });
});

test('follows the theme, the styles, the language and the display mode of the host', async ({ host }) => {
  await host.open();
  await host.finish();
  await shows(host, 'slide:257');
  const root = host.frame.locator('html');
  const background = () => host.frame.locator('main').evaluate((element) => getComputedStyle(element).backgroundColor);
  expect(await background()).toBe('rgb(243, 244, 241)');
  await host.notify('ui/notifications/host-context-changed', { theme: 'dark' });
  await expect(root).toHaveAttribute('data-theme', 'dark');
  expect(await background()).toBe('rgb(20, 23, 21)');
  await host.notify('ui/notifications/host-context-changed', { styles: { variables: { '--color-background-secondary': 'rgb(1, 2, 3)', '--color-background-primary': 'url(https://example.com/a.png)' } }, locale: 'ar-XB' });
  await expect(root).toHaveAttribute('dir', 'rtl');
  expect(await background()).toBe('rgb(1, 2, 3)');

  await host.notify('ui/notifications/host-context-changed', { locale: 'en-GB' });
  await host.frame.getByRole('button', { name: 'Full screen' }).click();
  await host.received('ui/request-display-mode');
  expect(host.of('ui/request-display-mode')).toEqual([{ mode: 'fullscreen' }]);
  await expect(host.frame.getByRole('button', { name: 'Leave full screen' })).toBeVisible();
});

test('tells its size when it changes, and fits in a narrow frame', async ({ host }) => {
  await host.open();
  await host.finish();
  await shows(host, 'slide:257');
  await expect.poll(() => host.of('ui/notifications/size-changed').at(-1)?.['height']).toBeGreaterThan(400);
  const before = host.of('ui/notifications/size-changed').length;
  await host.page.setViewportSize({ width: 340, height: 900 });
  await host.received('ui/notifications/size-changed', before + 1);
  await expect.poll(() => host.of('ui/notifications/size-changed').at(-1)?.['width']).toBeLessThanOrEqual(340);
  expect(await host.frame.locator('html').evaluate((element) => element.scrollWidth - element.clientWidth)).toBeLessThanOrEqual(0);
});

test('shows the slide in the room that the host gives', async ({ host }) => {
  host.context = { ...host.context, containerDimensions: { maxHeight: 460 } };
  await host.open();
  await host.finish();
  await shows(host, 'slide:257');
  const size = async () => {
    const { width, height } = (await canvas(host).boundingBox())!;
    return [Math.round(width), Math.round(height)];
  };
  expect(await size()).toEqual([356, 200]);
  await host.notify('ui/notifications/host-context-changed', { containerDimensions: { maxHeight: 560 } });
  await expect.poll(size).toEqual([533, 300]);
});

test('shows hostile text as text', async ({ host }) => {
  const hostile = '<img src=x onerror="parent.postMessage(1)"><script>alert(1)</script>';
  host.slides[1]!.title = hostile;
  host.findings = [{ ruleId: 'PSL0101', severity: 'error', ref: 'slide:257', message: hostile }];
  await host.open();
  await host.finish();
  await shows(host, 'slide:257');
  await expect(host.frame.getByText(hostile).first()).toBeVisible();
  expect(await host.frame.locator('img:not([src^="data:image/png;base64,"])').count()).toBe(0);
  expect(await host.frame.locator('script').count()).toBe(1);
});

test('shows what failed, and tries again', async ({ host }) => {
  let isBroken = true;
  host.override = (method, params) => (isBroken && method === 'tools/call' && params['name'] === 'render_slide' ? { isError: true, content: [{ type: 'text', text: '{"error":{"code":"PSA0501"}}' }] } : undefined);
  await host.open();
  await host.finish();
  await expect(host.frame.getByText('The slide could not be drawn.')).toBeVisible();
  await expect(host.frame.getByText('PSA0501')).toBeVisible();
  isBroken = false;
  await host.frame.getByRole('button', { name: 'Try again' }).click();
  await shows(host, 'slide:257');
});

test('lets go of the deck before it answers that it is taken away', async ({ host }) => {
  await host.open();
  await host.finish();
  await shows(host, 'slide:257');
  await host.say({ id: 'end', method: 'ui/resource-teardown', params: { reason: 'closed' } });
  await expect.poll(() => host.sent.find((message) => message.id === 'end')?.result).toEqual({});
  await expect(host.frame.locator('img')).toHaveCount(0);
  const { length } = host.sent;
  await host.page.setViewportSize({ width: 500, height: 500 });
  await host.finish();
  await host.page.waitForTimeout(200);
  expect(host.sent).toHaveLength(length);
});

test('is small enough and has its policy', () => {
  expect(Buffer.byteLength(VIEWER)).toBeLessThanOrEqual(300 * 1024);
  expect(VIEWER).toMatch(/http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'sha256-[^']+'; style-src 'sha256-[^']+'; img-src data:;/);
});

for (const theme of ['light', 'dark'] as const) {
  test(`has no finding of axe (${theme})`, async ({ host }) => {
    host.context = { ...host.context, theme };
    const check = async (view: string) => {
      const { violations } = await new AxeBuilder({ page: host.page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice']).analyze();
      expect(
        violations.map(({ id, impact, nodes }) => ({ id, impact, nodes: nodes.map((node) => `${node.target.join(' ')}: ${node.failureSummary}`) })),
        view,
      ).toEqual([]);
    };
    await host.open();
    await check('waiting');
    await host.finish();
    await shows(host, 'slide:257');
    await host.frame.getByText('Elements (3)').click();
    await clickAt(canvas(host), 0.2, 0.6);
    await host.received('ui/update-model-context');
    await check('a deck with a selection');
  });
}
