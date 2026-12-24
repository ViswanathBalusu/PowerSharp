import { readFile } from 'node:fs/promises';
import { expect, test } from './fixtures/app.ts';

test('a person gets a deck from an agent, changes it and takes it along (exit criterion 1)', async ({ app, page }) => {
  test.setTimeout(120_000);
  await app.signIn();
  // The key is no longer in the address.
  expect(page.url()).toMatch(/\/#\/$/);

  await page.getByRole('button', { name: 'New deck' }).click();
  await page.getByRole('dialog').getByLabel('Name').fill('Quarter');
  await page.getByRole('button', { name: 'Create' }).click();
  await expect(page.getByRole('heading', { name: 'Quarter' })).toBeVisible();
  await expect(page.getByText('No slides yet')).toBeVisible();

  await app.say('Make me a deck about the third quarter');
  await expect(app.card.getByRole('heading', { name: 'Build the deck from this outline?' })).toBeVisible();
  await expect(app.thumbnails).toHaveCount(0);
  await app.card.getByLabel('Title of slide 2').fill('Where we stand today');
  await app.card.getByRole('button', { name: 'Build with my changes (5 slides)' }).click();
  await expect(app.log.getByText('The deck is built.')).toBeVisible();
  await expect(app.thumbnails).toHaveCount(5);
  await expect(app.thumbnail(2)).toContainText('Where we stand today');
  await expect(app.log.getByText('You approved this with your changes.')).toBeVisible();

  await app.thumbnail(2).click();
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', 'Slide 2: Where we stand today');
  await expect(app.canvas).toHaveAttribute('data-map', /^slide:\d+ /);
  const box = (await app.canvas.boundingBox())!;
  await app.canvas.click({ position: { x: box.width / 3, y: box.height * 0.14 } });
  await expect(page.getByTestId('selected')).toHaveCount(1);
  await app.say('Make this shorter');
  await expect(app.log.getByText('I made the text shorter.')).toBeVisible();
  await expect(app.thumbnail(2)).toContainText('Q3 in one line');

  await app.say('Delete the last slide');
  await expect(app.card.getByText('Deletes 1 slide')).toBeVisible();
  await expect(app.thumbnails).toHaveCount(5);
  await app.card.getByRole('button', { name: 'Approve' }).click();
  await expect(app.thumbnails).toHaveCount(4);
  await expect(app.status).toContainText('Done');

  await page.getByRole('button', { name: 'Undo' }).click();
  await expect(app.thumbnails).toHaveCount(5);

  await page.getByRole('button', { name: 'Export' }).click();
  const dialog = page.getByRole('dialog', { name: 'Export' });
  await dialog.getByLabel('Format').selectOption('pdf');
  await dialog.getByRole('button', { name: 'Export' }).click();
  const [pdf] = await Promise.all([page.waitForEvent('download'), dialog.getByRole('button', { name: 'Download Quarter.pdf' }).click()]);
  expect((await readFile(await pdf.path())).subarray(0, 5).toString()).toBe('%PDF-');
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();

  const [deck] = await Promise.all([page.waitForEvent('download'), page.getByRole('button', { name: 'Download the deck' }).click()]);
  expect(deck.suggestedFilename()).toBe('Quarter.pptx');
  expect((await readFile(await deck.path())).subarray(0, 2).toString()).toBe('PK');
});
