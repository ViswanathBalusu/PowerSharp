import type { Page } from '@playwright/test';
import { expect, test, type App } from '../fixtures/app.ts';
import { call, edit } from '../../support/deck.ts';

interface Shape {
  ref: string;
  kind: string;
  altText?: string;
  bounds: { x: number; y: number; cx: number; cy: number };
  text?: { paragraphs: { text: string }[] };
}

/** What the server has of a slide, which is what counts. */
async function slideOf(app: App, workspace: string, slide: number): Promise<{ notes?: string; shapes: Shape[] }> {
  const view = await (await call(app.server, `/api/v1/workspaces/${workspace}/slides/${slide}/view?detail=layout`)).json();
  return (view as { deck: { slides: [{ notes?: string; shapes: Shape[] }] } }).deck.slides[0];
}

const boxOf = async (app: App) => (await app.page.getByTestId('handles').boundingBox())!;

async function drag(page: Page, from: { x: number; y: number }, by: { x: number; y: number }): Promise<void> {
  await page.mouse.move(from.x, from.y);
  await page.mouse.down();
  await page.mouse.move(from.x + by.x, from.y + by.y, { steps: 5 });
}

test('the text, the description and the notes are edited, each with one batch', async ({ app, page }) => {
  const id = await app.open('Words');
  const batches = app.batches();
  await app.thumbnail(2).click();
  await app.mapOf(257);
  await app.select('Shape 2');
  const [title, body] = (await slideOf(app, id, 257)).shapes;
  expect(body!.text!.paragraphs).toHaveLength(3);

  await page.getByRole('button', { name: 'Edit text' }).click();
  const dialog = page.getByRole('dialog', { name: 'Edit text' });
  const text = dialog.getByLabel('Text');
  await expect(text).toBeFocused();
  await expect(text).toHaveValue('Revenue grew 12% over last year\nChurn is down to 2.1%\nTwo launches moved into October');
  // Keys in the text are no commands for the element below.
  for (const key of ['End', 'x', 'Backspace', 'PageDown']) await page.keyboard.press(key);
  await expect(page.getByTestId('selected')).toHaveCount(1);
  const image = page.waitForResponse((response) => response.url().includes('/slides/257/image') && !response.url().includes(`rev=0&`));
  await text.fill('Revenue grew 15% over last year\nChurn is down to 2.1%\nTwo launches moved into October\n<b>And one more</b>');
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  // The slide is the picture that the server drew.
  expect((await image).ok()).toBe(true);
  expect((await slideOf(app, id, 257)).shapes[1]!.text!.paragraphs.map((paragraph) => paragraph.text)).toEqual([
    'Revenue grew 15% over last year',
    'Churn is down to 2.1%',
    'Two launches moved into October',
    '<b>And one more</b>',
  ]);
  expect(batches).toHaveLength(1);
  expect(typeof batches[0]!.ifMatchVersion).toBe('number');

  // A double click opens the text too.
  await page.keyboard.press('Escape');
  const place = title!.bounds;
  const canvas = (await app.canvas.boundingBox())!;
  const at = { x: ((place.x + place.cx / 2) / 12_192_000) * canvas.width, y: ((place.y + place.cy / 2) / 6_858_000) * canvas.height };
  await app.canvas.click({ position: at });
  await expect(page.getByTestId('handles')).toBeVisible();
  await page.mouse.dblclick(canvas.x + at.x, canvas.y + at.y);
  await expect(text).toHaveValue('Where we stand');
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();

  await page.getByRole('button', { name: 'Description' }).click();
  const about = page.getByRole('dialog', { name: 'Description' });
  await about.getByLabel('What the element shows').fill('The title');
  await about.getByRole('button', { name: 'Save' }).click();
  await expect(about).toBeHidden();
  expect((await slideOf(app, id, 257)).shapes[0]!.altText).toBe('The title');

  await page.getByRole('button', { name: 'Notes', exact: true }).click();
  const notes = page.getByRole('dialog', { name: 'Notes of the slide' });
  await notes.getByLabel('Notes').fill('Breathe.\nThen begin.');
  await notes.getByRole('button', { name: 'Save' }).click();
  await expect(notes).toBeHidden();
  await expect.poll(async () => (await slideOf(app, id, 257)).notes).toBe('Breathe.\nThen begin.');
  expect(batches).toHaveLength(3);
});

test('an element is moved and resized by pointer, by keyboard and by numbers', async ({ app, page }) => {
  const id = await app.open('Places');
  const batches = app.batches();
  await app.select('Shape 1');
  const [before] = (await slideOf(app, id, 256)).shapes;
  const scale = 12_192_000 / (await app.canvas.boundingBox())!.width;

  // By pointer. Escape calls a drag off.
  let box = await boxOf(app);
  await drag(page, { x: box.x + 60, y: box.y + box.height / 2 }, { x: 90, y: 40 });
  expect((await boxOf(app)).x).toBeCloseTo(box.x + 90, 0);
  await page.keyboard.press('Escape');
  await page.mouse.up();
  expect((await boxOf(app)).x).toBeCloseTo(box.x, 0);
  expect(batches).toHaveLength(0);
  await drag(page, { x: box.x + 60, y: box.y + box.height / 2 }, { x: 90, y: 40 });
  await page.mouse.up();
  await expect.poll(async () => (await slideOf(app, id, 256)).shapes[0]!.bounds.x).not.toBe(before!.bounds.x);
  const moved = (await slideOf(app, id, 256)).shapes[0]!.bounds;
  expect(Math.abs(moved.x - before!.bounds.x - 90 * scale)).toBeLessThan(2 * scale);
  expect(Math.abs(moved.y - before!.bounds.y - 40 * scale)).toBeLessThan(2 * scale);
  expect(moved.cx).toBe(before!.bounds.cx);
  // The element is still the one that is selected: the release was no click on what lies below.
  await expect(page.getByTestId('selected')).toHaveAttribute('data-ref', before!.ref);

  await expect(page.getByRole('button', { name: 'Undo' })).toBeEnabled();
  box = await boxOf(app);
  await drag(page, { x: box.x + box.width, y: box.y + box.height }, { x: -80, y: -20 });
  await page.mouse.up();
  await expect.poll(async () => (await slideOf(app, id, 256)).shapes[0]!.bounds.cx).toBeLessThan(moved.cx);
  const small = (await slideOf(app, id, 256)).shapes[0]!.bounds;
  expect([small.x, small.y]).toEqual([moved.x, moved.y]);
  expect(batches).toHaveLength(2);

  // By keyboard. A row of presses is one change.
  await expect(page.getByRole('button', { name: 'Position and size' })).toBeEnabled();
  await page.getByTestId('move').focus();
  for (const key of ['ArrowRight', 'ArrowRight', 'Shift+ArrowDown']) await page.keyboard.press(key);
  await expect.poll(async () => (await slideOf(app, id, 256)).shapes[0]!.bounds).toEqual({ ...small, x: small.x + 144_000, y: small.y + 360_000, xPct: expect.anything(), yPct: expect.anything() });
  expect(batches).toHaveLength(3);
  await expect(page.getByTestId('live-region')).toContainText('cm from the left');
  await page.getByTestId('resize 1 1').focus();
  await page.keyboard.press('ArrowLeft');
  await expect.poll(async () => (await slideOf(app, id, 256)).shapes[0]!.bounds.cx).toBe(small.cx - 72_000);

  // By numbers, without dragging.
  await expect(page.getByRole('button', { name: 'Position and size' })).toBeEnabled();
  await page.getByRole('button', { name: 'Position and size' }).click();
  const dialog = page.getByRole('dialog', { name: 'Position and size' });
  await dialog.getByLabel('From the left (cm)').fill('2.5');
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  expect((await slideOf(app, id, 256)).shapes[0]!.bounds).toMatchObject({ x: 900_000, cx: small.cx - 72_000 });
  expect(batches).toHaveLength(5);
  expect(new Set(batches.flatMap((batch) => batch.ops.map((operation) => operation.op)))).toEqual(new Set(['setBounds']));
});

test('who is quicker than the server makes one edit after the other, and none is refused', async ({ app, page }) => {
  const id = await app.open('Quick');
  const batches = app.batches();
  const versions: { versionBefore: number; versionAfter: number }[] = [];
  page.on('response', async (response) => {
    if (response.url().endsWith('/operations') && response.ok()) versions.push((await response.json()) as (typeof versions)[number]);
  });
  /** Holds the next answer to an address back until it is let go. */
  const hold = async (url: RegExp) => {
    let release = () => {};
    let isHeld = false;
    const released = new Promise<void>((resolve) => (release = resolve));
    await page.route(
      url,
      async (route) => {
        const response = await route.fetch();
        isHeld = true;
        await released;
        await route.fulfill({ response });
      },
      { times: 1 },
    );
    return { release, held: () => expect.poll(() => isHeld).toBe(true) };
  };
  await app.select('Shape 1');
  const [before] = (await slideOf(app, id, 256)).shapes;

  // The server has moved the element, but the page has no answer yet when the person takes the slide two places along.
  const answer = await hold(/\/operations$/);
  await page.getByTestId('move').focus();
  await page.keyboard.press('ArrowRight');
  await answer.held();
  await app.thumbnail(1).focus();
  await page.keyboard.press('Alt+ArrowDown');
  await page.keyboard.press('Alt+ArrowDown');
  expect(batches).toHaveLength(1);
  answer.release();
  await expect(app.thumbnail(3)).toContainText('Q3 review');
  await expect.poll(() => versions.length).toBe(3);

  // The page knows that the element was moved, but has not read the slide again when the person changes its text.
  const contents = await hold(/\/slides\/256\/view/);
  await page.getByTestId('move').focus();
  await page.keyboard.press('ArrowRight');
  await contents.held();
  await expect(page.getByRole('button', { name: 'Edit text' })).toBeEnabled();
  await page.getByRole('button', { name: 'Edit text' }).click();
  const dialog = page.getByRole('dialog', { name: 'Edit text' });
  await dialog.getByLabel('Text').fill('Quickly');
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog.getByRole('button', { name: 'Saving…' })).toBeDisabled();
  expect(batches).toHaveLength(4);
  contents.release();
  await expect(dialog).toBeHidden();
  await expect(app.thumbnail(3)).toContainText('Quickly');

  await expect.poll(() => versions.length).toBe(5);
  expect(batches.slice(1).map((batch) => batch.ifMatchVersion)).toEqual(versions.slice(0, -1).map((version) => version.versionAfter));
  const [after] = (await slideOf(app, id, 256)).shapes;
  expect(after!.bounds.x).toBe(before!.bounds.x + 144_000);
  expect(after!.text!.paragraphs.map((paragraph) => paragraph.text)).toEqual(['Quickly']);
  await expect(app.conflict).toHaveCount(0);
});

test('elements are deleted, and a refused edit shows the slide of the server again', async ({ app, page }) => {
  const id = await app.open('Refused');
  await app.select('Shape 1');
  const box = await boxOf(app);
  const { ref, bounds } = (await slideOf(app, id, 256)).shapes[0]!;
  // The page has heard of a change when it has read the slide again.
  const heard = () => page.waitForResponse((response) => response.url().includes('/slides/256/view')).then((response) => response.finished());
  let read = heard();
  await edit(app.server, id, { op: 'setLocks', target: ref, locks: { move: true, select: true } });
  await read;
  await drag(page, { x: box.x + 60, y: box.y + box.height / 2 }, { x: 90, y: 40 });
  await page.mouse.up();
  await expect(page.getByRole('alert').filter({ hasText: 'The element was not moved' })).toContainText('PSA0905');
  expect((await boxOf(app)).x).toBeCloseTo(box.x, 0);
  expect((await slideOf(app, id, 256)).shapes[0]!.bounds).toEqual(bounds);

  read = heard();
  await edit(app.server, id, { op: 'setLocks', target: ref, locks: { move: false, select: false } });
  await read;
  const count = (await slideOf(app, id, 256)).shapes.length;
  await page.getByRole('list', { name: 'Elements of the slide' }).getByRole('button').first().focus();
  await page.keyboard.press('Delete');
  await expect.poll(async () => (await slideOf(app, id, 256)).shapes.length).toBe(count - 1);
  await expect(page.getByTestId('selected')).toHaveCount(0);
  await page.getByRole('button', { name: 'Undo' }).click();
  await expect.poll(async () => (await slideOf(app, id, 256)).shapes.length).toBe(count);
});

test('slides are added, copied, hidden, moved and deleted', async ({ app, page }) => {
  await app.open('Order');
  const batches = app.batches();
  const titles = () => app.thumbnails.evaluateAll((items) => items.map((item) => item.querySelector('bdi')!.textContent));
  const all = ['Q3 review', 'Where we stand', 'Revenue by quarter', 'What worked, what did not', 'Next steps'];
  await expect.poll(titles).toEqual(all);

  await app.thumbnail(2).click();
  await page.getByRole('button', { name: 'Hide the slide' }).click();
  await expect(app.thumbnail(2)).toContainText('Hidden');
  await page.getByRole('button', { name: 'Show the slide again' }).click();
  await expect(app.thumbnail(2)).not.toContainText('Hidden');
  await page.getByRole('button', { name: 'Move the slide back' }).click();
  await expect.poll(titles).toEqual([all[0], all[2], all[1], all[3], all[4]]);

  // By keyboard the slide goes along with the arrow keys, and the focus stays on it.
  await app.thumbnail(3).focus();
  await page.keyboard.press('Alt+ArrowUp');
  await expect.poll(titles).toEqual(all);
  await expect(app.thumbnail(2)).toBeFocused();

  // By pointer: the first slide goes behind the third.
  const [from, to] = [(await app.thumbnail(1).boundingBox())!, (await app.thumbnail(3).boundingBox())!];
  await drag(page, { x: from.x + 60, y: from.y + 40 }, { x: 0, y: to.y - from.y + to.height * 0.8 - 40 });
  await page.mouse.up();
  await expect.poll(titles).toEqual([all[1], all[2], all[0], all[3], all[4]]);

  await page.getByRole('button', { name: 'Duplicate the slide' }).click();
  await expect(app.thumbnails).toHaveCount(6);
  await expect(app.thumbnail(4)).toHaveAttribute('aria-current', 'true');
  await page.getByRole('button', { name: 'Add a slide' }).click();
  await page.getByRole('dialog', { name: 'Which kind of slide?' }).getByRole('button', { name: 'Two columns' }).click();
  await expect(app.thumbnails).toHaveCount(7);
  await expect(app.thumbnail(5)).toHaveAttribute('aria-current', 'true');
  await expect(app.thumbnail(5)).toContainText('No title');
  await page.getByRole('button', { name: 'Delete the slide' }).click();
  await expect(app.thumbnails).toHaveCount(6);
  expect(batches.map((batch) => batch.ops.map((operation) => operation.op).join())).toEqual([
    'setSlideHidden',
    'setSlideHidden',
    'moveSlide',
    'moveSlide',
    'moveSlide',
    'duplicateSlide',
    'addSlide',
    'deleteSlide',
  ]);
});
