import { App, expect, test } from '../fixtures/app.ts';
import { watch } from '../fixtures/cspGuard.ts';

test('two tabs stay in step, and of two edits at one version one is refused and shown', async ({ app, page, browser, server, sample }) => {
  const id = await app.open('Both');
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  const check = await watch(context, [server.origin]);
  const other = new App(await context.newPage(), server, sample);
  await other.signIn();
  await other.page.goto(`${server.origin}/#/w/${id}`);
  await other.mapOf(256);

  // An edit in one tab is in the other one.
  await app.thumbnail(5).click();
  await page.getByRole('button', { name: 'Delete the slide' }).click();
  await expect(app.thumbnails).toHaveCount(4);
  await expect(other.thumbnails).toHaveCount(4);

  // Both tabs change the deck that they show at the same moment, and the first one is faster.
  let isLate = false;
  await other.page.route('**/operations', async (route) => {
    // Taking the route away would let the request go.
    if (isLate) return route.continue();
    isLate = true;
    await app.thumbnail(1).click();
    await page.getByRole('button', { name: 'Hide the slide' }).click();
    await expect(app.thumbnail(1)).toContainText('Hidden');
    await route.continue();
  });
  await other.thumbnail(2).click();
  await other.page.getByRole('button', { name: 'Move the slide back' }).click();
  await expect(other.conflict).toContainText('The slide was not moved');
  await expect(other.conflict).toContainText('You: Hid or showed slides');
  await expect(other.conflict).toContainText('PSA3801');
  await expect(other.thumbnail(1)).toContainText('Hidden');
  await expect(other.thumbnail(2)).toContainText('Where we stand');
  await expect(app.thumbnail(2)).toContainText('Where we stand');
  // The change can be made again for the deck as it is now, and then the notice goes.
  await other.page.getByRole('button', { name: 'Move the slide back' }).click();
  await expect(other.thumbnail(3)).toContainText('Where we stand');
  await expect(app.thumbnail(3)).toContainText('Where we stand');
  await expect(other.conflict).toHaveCount(0);
  check();
  await context.close();
});

test('a text that was changed while somebody writes is shown before it is replaced', async ({ app, page, browser, server, sample }) => {
  const id = await app.open('Same text');
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  const other = new App(await context.newPage(), server, sample);
  await other.signIn();
  await other.page.goto(`${server.origin}/#/w/${id}`);
  await other.mapOf(256);

  await app.select('Shape 1');
  await page.getByRole('button', { name: 'Edit text' }).click();
  const mine = page.getByRole('dialog', { name: 'Edit text' });
  await mine.getByLabel('Text').fill('Mine');

  await other.select('Shape 1');
  await other.page.getByRole('button', { name: 'Edit text' }).click();
  const theirs = other.page.getByRole('dialog', { name: 'Edit text' });
  await theirs.getByLabel('Text').fill('Theirs');
  await theirs.getByRole('button', { name: 'Save' }).click();
  await expect(theirs).toBeHidden();

  await expect(mine.getByTestId('stale')).toContainText('Theirs');
  await expect(mine.getByLabel('Text')).toHaveValue('Mine');
  await mine.getByRole('button', { name: 'Replace it with mine' }).click();
  await expect(mine).toBeHidden();
  await expect(app.thumbnail(1)).toContainText('Mine');
  await expect(other.thumbnail(1)).toContainText('Mine');
  await context.close();
});
