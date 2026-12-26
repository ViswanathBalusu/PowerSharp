import type { Locator, Page } from '@playwright/test';
import { expect, tabKey, test, type App } from '../fixtures/app.ts';
import { call, createWorkspace, edit } from '../../support/deck.ts';

const dialog = (page: Page): Locator => page.getByRole('dialog');

/** Opens a command as a person does who has only a keyboard. */
async function openByKeys(page: Page, name: string, tab: string): Promise<void> {
  await page.getByTestId('open-commands').focus();
  await page.keyboard.press('Enter');
  await expect(dialog(page)).toBeVisible();
  await goTo(page, dialog(page).getByRole('button', { name, exact: true }), tab);
  await page.keyboard.press('Enter');
  await expect(dialog(page).getByRole('heading', { name })).toBeVisible();
}

/** Presses the key for the next control until one has the focus. */
async function goTo(page: Page, target: Locator, tab: string): Promise<void> {
  for (let i = 0; i < 30; i++) {
    if (await target.evaluate((element) => element === document.activeElement)) return;
    await page.keyboard.press(tab);
  }
  await expect(target).toBeFocused();
}

async function startByKeys(page: Page, tab: string): Promise<void> {
  await goTo(page, dialog(page).getByRole('button', { name: 'Start' }), tab);
  await page.keyboard.press('Enter');
}

const versionOf = async (app: App, id: string): Promise<number> =>
  ((await (await call(app.server, `/api/v1/workspaces/${id}/state`)).json()) as { workspace: { version: number } }).workspace.version;

/** The sample deck, whose chart says nothing to a person who cannot see it. */
async function withoutTexts(app: App): Promise<Uint8Array<ArrayBuffer>> {
  const id = await createWorkspace(app.server, 'Bare', app.sample);
  const slide = await (await call(app.server, `/api/v1/workspaces/${id}/slides/258/view?detail=layout`)).text();
  const chart = [...slide.matchAll(/slide:258\/shape:\d+/g)].at(-1)![0];
  await edit(app.server, id, { op: 'setAltText', target: chart, altText: '' });
  return new Uint8Array(await (await call(app.server, `/api/v1/workspaces/${id}/deck`)).arrayBuffer());
}

test('a deck is made from words and a source, after its plan was shown', async ({ app, page, browserName }) => {
  const tab = tabKey(browserName);
  await app.open('From sources', 'empty');
  await app.composer.fill('Half a thought');
  await page.getByTestId('open-commands').click();
  // An empty deck has nothing to translate or to ask about.
  await expect(dialog(page).getByRole('button', { name: 'Translate into a new deck' })).toBeDisabled();
  await page.keyboard.press('Escape');

  await openByKeys(page, 'Make a deck from sources', tab);
  // Nothing goes out without what the person wants.
  await startByKeys(page, tab);
  await expect(dialog(page).getByText('Fill this in first.')).toBeVisible();
  await goTo(page, dialog(page).getByLabel('What should the deck say'), tab === 'Tab' ? 'Shift+Tab' : 'Alt+Shift+Tab');
  await page.keyboard.type('Our third quarter, for the board');
  await dialog(page).getByTestId('attach-input').setInputFiles({ name: 'report.md', mimeType: 'text/markdown', buffer: Buffer.from('# Q3\n\nRevenue grew 12% over last year.') });
  await expect(dialog(page).getByText('report.md')).toBeVisible();
  await expect(dialog(page).getByTestId('model-notice')).toContainText('go to the model');
  await startByKeys(page, tab);

  await expect(app.log.getByText(/^Make this deck with generate_presentation from the attached files/)).toBeVisible();
  await expect(app.card.getByRole('button', { name: /^Build/ })).toBeVisible();
  await expect(app.thumbnails).toHaveCount(0);
  await app.card.getByRole('button', { name: /^Build/ }).click();
  await expect(app.log.getByText('The deck is made.')).toBeVisible();
  await expect(app.thumbnails).toHaveCount(5);
  await expect(app.composer).toHaveValue('Half a thought');
});

for (const { name, command, text } of [
  { name: 'alternative texts', command: 'Describe the pictures', text: 'Revenue grows in every quarter' },
  { name: 'notes', command: 'Write speaker notes', text: 'Say what changed, and why.' },
]) {
  test(`${name} are shown before they are written, and undone in one step`, async ({ app, page, browserName }) => {
    const tab = tabKey(browserName);
    const id = await app.open('Texts', await withoutTexts(app));
    const before = await versionOf(app, id);
    const start = async () => {
      await openByKeys(page, command, tab);
      await startByKeys(page, tab);
      await expect(dialog(page)).toHaveCount(0);
    };

    await start();
    await app.card.getByRole('button', { name: 'Leave the deck' }).click();
    await expect(app.log.getByText('I wrote nothing.')).toBeVisible();
    expect(await versionOf(app, id)).toBe(before);

    await start();
    await expect(app.card.getByRole('button', { name: 'Write them' })).toBeVisible();
    await expect(app.log.getByText(text).last()).toBeVisible();
    expect(await versionOf(app, id)).toBe(before);
    await app.card.getByRole('button', { name: 'Write them' }).click();
    await expect(app.log.getByText('The texts are in the deck.')).toBeVisible();
    expect(await versionOf(app, id)).toBeGreaterThan(before);

    const undo = page.getByRole('button', { name: 'Undo', exact: true });
    await undo.click();
    await expect(undo).toBeDisabled();
  });
}

test('a translation is made in a copy, and the deck stays', async ({ app, page, browserName }) => {
  const tab = tabKey(browserName);
  const id = await app.open('Autumn');
  const before = await versionOf(app, id);
  await openByKeys(page, 'Translate into a new deck', tab);
  await startByKeys(page, tab);
  await expect(dialog(page).getByText('Fill this in first.')).toBeVisible();
  await dialog(page).getByLabel('Language').selectOption('de-DE');
  await startByKeys(page, tab);

  await expect(page.getByRole('heading', { name: 'Autumn (German (Germany))' })).toBeVisible();
  await expect(app.log.getByText(/^Translate this deck into de-DE/)).toBeVisible();
  await expect(app.log.getByText('The copy is translated.')).toBeVisible();
  await expect(app.thumbnail(1)).toContainText('DE Q3 review');
  expect(page.url()).not.toContain(id);
  expect(page.url()).not.toContain('Translate');
  expect(await versionOf(app, id)).toBe(before);
  // The request goes out once.
  await page.reload();
  await expect(app.log.getByText(/^Translate this deck into de-DE/)).toHaveCount(1);
  await page.goBack();
  await expect(app.thumbnail(1)).toContainText('Q3 review');
  await expect(app.thumbnail(1)).not.toContainText('DE');
});

test('a review and a question change nothing', async ({ app, page, browserName }) => {
  const tab = tabKey(browserName);
  const id = await app.open('Read only');
  const before = await versionOf(app, id);
  await openByKeys(page, 'Review the deck', tab);
  await startByKeys(page, tab);
  await expect(app.log.getByText('Say the number first on')).toBeVisible();
  await expect(app.log.getByText('Reviewed the deck')).toBeVisible();

  await openByKeys(page, 'Ask about the deck', tab);
  await goTo(page, dialog(page).getByLabel('Question'), tab);
  await page.keyboard.type('How did revenue do?');
  await dialog(page).getByText('What the agent is told').click();
  const request = await dialog(page).getByTestId('command-request').innerText();
  // What goes along is named, and can be taken away.
  await expect(dialog(page).getByText('Slide 1')).toBeVisible();
  await dialog(page).getByRole('button', { name: 'Do not mention slide 1' }).click();
  const sent = page.waitForRequest((item) => item.url().endsWith('/agui'));
  await startByKeys(page, tab);
  const body = (await sent).postData()!;
  expect(body).not.toContain('slide:256');
  expect(JSON.stringify(JSON.parse(body))).toContain(JSON.stringify(request).slice(1, -1));
  await expect(app.log.getByText('Revenue grew by 12 percent, says')).toBeVisible();
  expect(await versionOf(app, id)).toBe(before);
});

test('a command waits for the agent, and a refused one keeps what was written', async ({ app, page }) => {
  await app.open('Busy');
  await app.say('A long answer, please');
  await expect(app.status.getByRole('button', { name: 'Stop' })).toBeVisible();
  await page.getByTestId('open-commands').click();
  await dialog(page).getByRole('button', { name: 'Ask about the deck' }).click();
  await dialog(page).getByLabel('Question').fill('What now?');
  await expect(dialog(page).getByRole('button', { name: 'Start' })).toBeDisabled();
  await expect(dialog(page).getByText('The agent is working')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.getByTestId('open-commands')).toBeFocused();
  await app.status.getByRole('button', { name: 'Stop' }).click();
  await expect(app.status).toContainText('Stopped');

  await page.route('**/agui', (route) => route.fulfill({ status: 503, contentType: 'application/problem+json', body: '{"status":503,"title":"Busy","code":"PSA4109"}' }));
  await page.getByTestId('open-commands').click();
  await dialog(page).getByRole('button', { name: 'Ask about the deck' }).click();
  await dialog(page).getByRole('button', { name: 'Start' }).click();
  await expect(app.log.getByText('PSA4109')).toBeVisible();
  await page.getByTestId('open-commands').click();
  await dialog(page).getByRole('button', { name: 'Ask about the deck' }).click();
  await expect(dialog(page).getByLabel('Question')).toHaveValue('What now?');
});
