import { expect, test } from '../fixtures/app.ts';

test('the key leaves the address and the history, and stays in this tab only', async ({ app, page, context }) => {
  await app.signIn();
  const kept = await page.evaluate(async () => ({ local: localStorage.length, session: sessionStorage.length, cookies: document.cookie, databases: (await indexedDB.databases()).length }));
  expect(kept).toEqual({ local: 0, session: 1, cookies: '', databases: 0 });
  await page.reload();
  await expect(page.getByRole('heading', { name: 'Decks', exact: true })).toBeVisible();
  await page.goBack().catch(() => null);
  expect(page.url()).not.toContain('token');

  const other = await context.newPage();
  await other.goto(app.server.origin);
  await expect(other.getByText('Open the address that the server printed')).toBeVisible();
});

test('a key that the server does not take is refused with its code', async ({ app, page }) => {
  await page.goto(`${app.server.origin}/#token=${'x'.repeat(43)}`);
  await expect(page.getByRole('alert').filter({ hasText: '401' })).toBeVisible();
  // The address of the running server works in the same tab.
  await page.goto(`${app.server.origin}/#token=${app.server.token}`);
  await expect(page.getByRole('heading', { name: 'Decks', exact: true })).toBeVisible();
});

test('an address that leads nowhere says so', async ({ app, page }) => {
  await app.signIn();
  await page.goto(`${app.server.origin}/#/nowhere/at/all`);
  await expect(page.getByRole('heading', { name: 'This page does not exist' })).toBeVisible();
  await page.goto(`${app.server.origin}/#/w/00000000000000000000000000000000`);
  await expect(page.getByRole('heading', { name: 'This deck cannot be opened' })).toBeVisible();
  await expect(page.getByRole('main')).toContainText('PSA4101');
});
