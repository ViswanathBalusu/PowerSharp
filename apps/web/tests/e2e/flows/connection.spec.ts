import { App, expect, test } from '../fixtures/app.ts';
import { call } from '../../support/deck.ts';

test('a lost connection is shown, and what was missed comes when it is back', async ({ page, server, sample, line }) => {
  const app = new App(page, server, sample, line.origin);
  const id = await app.open('Line');
  const lost = page.getByTestId('connection-lost');
  await expect(app.thumbnail(1).locator('img')).toBeVisible();
  line.cut();
  await expect(lost).toBeVisible();
  await expect(lost).toContainText('NETWORK');
  // The deck stays on the page, and meanwhile it changes elsewhere.
  await expect(app.thumbnails).toHaveCount(5);
  await call(server, `/api/v1/workspaces/${id}`, { method: 'PATCH', body: JSON.stringify({ title: 'Renamed elsewhere' }), headers: { 'Content-Type': 'application/json' } });
  line.restore();
  await lost.getByRole('button', { name: /^Try again/ }).click();
  await expect(lost).toBeHidden();
  await expect(page.getByRole('heading', { name: 'Renamed elsewhere' })).toBeVisible();
});

test('a line that breaks during a run says so, and the next message works', async ({ page, server, sample, line }) => {
  const app = new App(page, server, sample, line.origin);
  await app.open('Break');
  await app.say('Give me a long answer');
  await expect(app.log.getByText('Sentence 3 of a long answer.')).toBeVisible();
  line.cut();
  await expect(page.getByRole('alert').filter({ hasText: 'The connection to the agent broke off.' })).toBeVisible();
  line.restore();
  await page.getByRole('button', { name: /^Try again/ }).click();
  await expect(page.getByTestId('connection-lost')).toBeHidden();
  await expect(app.status).toContainText(/Stopped|Failed/);
  await app.say('Hello');
  await expect(app.log.getByText('I have nothing to change.')).toBeVisible();
});
