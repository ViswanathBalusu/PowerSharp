import { expect, test } from '../fixtures/app.ts';

test('a deck of the person is brought in, renamed, downloaded and deleted', async ({ app, page, sample }) => {
  await app.signIn();
  await page.getByRole('button', { name: 'New deck' }).click();
  const dialog = page.getByRole('dialog', { name: 'New deck' });
  await dialog.getByLabel('A deck of mine').check();
  await dialog.getByRole('button', { name: 'Create' }).click();
  await expect(dialog.getByRole('alert')).toContainText('Choose a file first.');

  await dialog.getByLabel('File').setInputFiles({ name: 'broken.pptx', mimeType: 'application/octet-stream', buffer: Buffer.from('this is no deck') });
  await dialog.getByRole('button', { name: 'Create' }).click();
  await expect(dialog.getByRole('alert')).toContainText(/PSA\d{4}/);

  await dialog.getByLabel('File').setInputFiles({ name: 'mine.pptx', mimeType: 'application/octet-stream', buffer: Buffer.from(sample) });
  await dialog.getByLabel('Name').fill('Brought in');
  await dialog.getByRole('button', { name: 'Create' }).click();
  await expect(page.getByRole('heading', { name: 'Brought in' })).toBeVisible();
  await expect(app.thumbnails).toHaveCount(5);

  await page.getByRole('link', { name: 'All decks' }).click();
  await page.getByRole('button', { name: 'Rename Brought in' }).click();
  await page.getByRole('dialog').getByLabel('Name').fill('A better name');
  await page.getByRole('dialog').getByRole('button', { name: 'Rename' }).click();
  await expect(page.getByRole('link', { name: 'A better name' })).toBeVisible();
  await expect(page.getByRole('listitem').filter({ hasText: 'A better name' })).toContainText('5 slides');

  const [file] = await Promise.all([page.waitForEvent('download'), page.getByRole('button', { name: 'Download A better name' }).click()]);
  expect(file.suggestedFilename()).toBe('A better name.pptx');

  await page.getByRole('button', { name: 'Delete A better name' }).click();
  const confirmation = page.getByRole('dialog', { name: 'Delete “A better name”?' });
  await confirmation.getByRole('button', { name: 'Keep it' }).click();
  await expect(page.getByRole('link', { name: 'A better name' })).toBeVisible();
  await page.getByRole('button', { name: 'Delete A better name' }).click();
  await confirmation.getByRole('button', { name: 'Delete the deck' }).click();
  await expect(page.getByRole('link', { name: 'A better name' })).toHaveCount(0);
});

test('a deck starts from a template of the server', async ({ app, page }) => {
  const sent: unknown[] = [];
  await page.route('**/api/v1/templates', (route) => route.fulfill({ json: { templates: [{ id: 'house', name: 'House style' }] } }));
  await page.route('**/api/v1/workspaces', async (route) => {
    if (route.request().method() !== 'POST') return route.continue();
    sent.push(route.request().postDataJSON());
    return route.fulfill({ status: 422, contentType: 'application/problem+json', json: { title: 'x', status: 422, detail: 'The template is gone.', code: 'PSA4110', hint: 'Choose another one.' } });
  });
  await app.signIn();
  await page.getByRole('button', { name: 'New deck' }).click();
  await page.getByLabel('A template').check();
  await page.getByLabel('Template', { exact: true }).selectOption('House style');
  await page.getByRole('button', { name: 'Create' }).click();
  await expect(page.getByRole('dialog').getByRole('alert')).toContainText('The template is gone. Choose another one. Code PSA4110', { useInnerText: false });
  expect(sent).toEqual([{ templateId: 'house' }]);
});
