import { expect, test } from '../fixtures/app.ts';
import { call } from '../../support/deck.ts';

const PIXEL = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');

test('files are attached by button and by drop, and a refused one has its code', async ({ app, page }) => {
  await app.open('Files');
  const chips = page.getByRole('list', { name: 'Goes with your message' });
  await page.getByTestId('attach-input').setInputFiles([
    { name: 'logo.png', mimeType: 'image/png', buffer: PIXEL },
    { name: 'program.exe', mimeType: 'application/octet-stream', buffer: Buffer.from('MZ\0\0') },
  ]);
  await expect(chips).toContainText('logo.png');
  await expect(page.getByRole('alert').filter({ hasText: '“program.exe” was not attached' })).toContainText('PSA4112');
  await page.getByRole('button', { name: /^Dismiss/ }).click();

  const transfer = await page.evaluateHandle((base64) => {
    const data = new DataTransfer();
    data.items.add(new File([Uint8Array.from(atob(base64), (c) => c.charCodeAt(0))], 'dropped.png', { type: 'image/png' }));
    return data;
  }, PIXEL.toString('base64'));
  const log = page.getByRole('region', { name: 'Messages' });
  for (const type of ['dragenter', 'dragover', 'drop']) await log.dispatchEvent(type, { dataTransfer: transfer });
  await expect(chips).toContainText('dropped.png');
  await chips.getByRole('button', { name: 'Remove logo.png' }).click();
  await app.say('Use this picture');
  await expect(log.getByText('dropped.png')).toBeVisible();
  await expect(app.log.getByText('I have nothing to change.')).toBeVisible();
  await expect(chips).not.toContainText('dropped.png');
});

test('undo and redo follow the state, and a refusal is shown', async ({ app, page }) => {
  await app.open('History');
  const undo = page.getByRole('button', { name: 'Undo' });
  const redo = page.getByRole('button', { name: 'Redo' });
  await expect(undo).toBeDisabled();
  await expect(redo).toBeDisabled();
  await app.say('Make this shorter');
  await expect(app.thumbnail(1)).toContainText('Q3 in one line');
  await expect(app.status).toContainText('Done');
  await undo.click();
  await expect(app.thumbnail(1)).not.toContainText('Q3 in one line');
  await expect(undo).toBeDisabled();
  await page.getByRole('heading', { name: 'History' }).click();
  await page.keyboard.press('Control+Shift+Z');
  await expect(app.thumbnail(1)).toContainText('Q3 in one line');
  await expect(redo).toBeDisabled();

  // Somebody else was faster: the version is no longer that of the deck.
  await page.route('**/undo', (route) => route.continue({ postData: JSON.stringify({ ifMatchVersion: 1 }) }));
  await undo.click();
  await expect(page.getByRole('alert').filter({ hasText: 'The change was not undone' })).toContainText('PSA3801');
  await expect(app.thumbnail(1)).toContainText('Q3 in one line');
});

test('every format that the server has is offered, and pictures come as one archive', async ({ app, page }) => {
  const id = await app.open('Formats');
  const config = (await (await call(app.server, '/api/v1/config')).json()) as { exportFormats: { formats: { format: string; available: boolean }[] } };
  await page.getByRole('button', { name: 'Export' }).click();
  const dialog = page.getByRole('dialog', { name: 'Export' });
  const values = await dialog.getByRole('option').evaluateAll((options) => options.map((option) => (option as HTMLOptionElement).value));
  expect(values).toEqual(config.exportFormats.formats.filter((format) => format.available).map((format) => format.format));
  await dialog.getByLabel('Format').selectOption('png');
  await dialog.getByRole('button', { name: 'Export' }).click();
  const [file] = await Promise.all([page.waitForEvent('download'), dialog.getByRole('button', { name: 'Download Formats png.zip' }).click()]);
  expect(file.suggestedFilename()).toBe('Formats png.zip');

  await page.route(`**/workspaces/${id}/exports`, (route) => route.fulfill({ status: 422, contentType: 'application/problem+json', json: { title: 'x', status: 422, detail: 'No.', code: 'PSA2701' } }));
  await dialog.getByRole('button', { name: 'Export' }).click();
  await expect(dialog.getByRole('alert')).toContainText('PSA2701');
});
