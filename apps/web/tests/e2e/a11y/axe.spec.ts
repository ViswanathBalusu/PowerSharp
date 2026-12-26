import { AxeBuilder } from '@axe-core/playwright';
import type { Page } from '@playwright/test';
import { expect, test } from '../fixtures/app.ts';
import { edit } from '../../support/deck.ts';

async function check(page: Page, view: string): Promise<void> {
  const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice']).analyze();
  const found = violations.map(({ id, impact, nodes }) => ({ id, impact, nodes: nodes.map((node) => `${node.target.join(' ')}: ${node.failureSummary}`) }));
  expect(found, view).toEqual([]);
}

for (const colorScheme of ['light', 'dark'] as const) {
  test(`no view has a finding of axe (${colorScheme})`, async ({ app, page }) => {
    test.setTimeout(180_000);
    await page.emulateMedia({ colorScheme, reducedMotion: 'reduce' });
    await page.goto(app.server.origin);
    await expect(page.getByText('Open the address')).toBeVisible();
    await check(page, 'signed out');

    await app.open('Checks');
    await page.getByText(/^Elements/).click();
    await page.getByRole('list', { name: 'Elements of the slide' }).getByRole('button').first().click();
    await app.say('What would you change?');
    await expect(app.status).toContainText('Done');
    await check(page, 'a deck with a selection and an answer');

    await app.say('Delete the last slide');
    await expect(app.card.getByRole('button', { name: 'Enlarge: Slide 5, before' }).locator('img')).toBeVisible();
    await check(page, 'an approval');
    await app.card.getByRole('button', { name: 'Enlarge: Slide 5, before' }).click();
    await expect(page.getByRole('dialog').getByRole('img')).toBeVisible();
    await check(page, 'a preview');
    await page.keyboard.press('Escape');
    await app.card.getByRole('button', { name: 'Decline…' }).click();
    await check(page, 'a declined approval');
    await app.card.getByRole('button', { name: 'Cancel this request' }).click();
    await expect(app.card).toHaveCount(0);

    await app.say('Make me a deck');
    await expect(app.card.getByRole('button', { name: /^Build/ })).toBeVisible();
    await check(page, 'an outline');
    await app.card.getByRole('button', { name: 'Cancel this request' }).click();
    await expect(app.card).toHaveCount(0);

    await app.say('Ask me');
    await app.card.getByRole('button', { name: 'Answer' }).click();
    await expect(app.card.getByText('Fill this in.').first()).toBeVisible();
    await check(page, 'a form with errors');
    await page.setViewportSize({ width: 360, height: 740 });
    await check(page, 'a phone');
    await page.setViewportSize({ width: 1440, height: 900 });
    await app.card.getByRole('button', { name: 'Cancel this request' }).click();
    await expect(app.card).toHaveCount(0);

    await app.say('Who is it for?');
    await expect(app.card.getByRole('button', { name: 'The board' })).toBeVisible();
    await check(page, 'a choice');
    await app.card.getByRole('button', { name: 'Cancel this request' }).click();
    await expect(app.card).toHaveCount(0);

    await app.say('Please fail');
    await expect(app.log.getByText('PSA4109')).toBeVisible();
    await page.getByTestId('attach-input').setInputFiles({ name: 'program.exe', mimeType: 'application/octet-stream', buffer: Buffer.from('MZ\0\0') });
    await expect(page.getByText('PSA4112')).toBeVisible();
    await check(page, 'failures');

    await page.getByRole('button', { name: 'Export' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Export' }).click();
    await expect(page.getByRole('button', { name: 'Download Checks.pdf' })).toBeVisible();
    await check(page, 'exports');
    await page.keyboard.press('Escape');

    for (const command of ['Make a deck from sources', 'Write speaker notes', 'Translate into a new deck', 'Ask about the deck']) {
      await page.getByTestId('open-commands').click();
      if (command === 'Make a deck from sources') await check(page, 'the commands');
      await page.getByRole('dialog').getByRole('button', { name: command }).click();
      await page.getByRole('dialog').getByRole('button', { name: 'Start' }).click({ trial: true });
      if (command !== 'Write speaker notes') await page.getByRole('dialog').getByRole('button', { name: 'Start' }).click();
      await check(page, command);
      await page.keyboard.press('Escape');
    }

    await page.getByRole('link', { name: 'All decks' }).click();
    await expect(page.getByRole('link', { name: 'Checks' }).first()).toBeVisible();
    await check(page, 'the list of decks');
    await page.getByRole('button', { name: 'New deck' }).click();
    await page.getByLabel('A deck of mine').check();
    await check(page, 'a new deck');
    await page.keyboard.press('Escape');
    await page.getByRole('button', { name: 'Rename Checks' }).first().click();
    await check(page, 'another name');
    await page.keyboard.press('Escape');
    await page.getByRole('button', { name: 'Delete Checks' }).first().click();
    await check(page, 'a deletion');
  });

  test(`no view of the quick edits, the check and the versions has a finding of axe (${colorScheme})`, async ({ app, page }) => {
    test.setTimeout(180_000);
    await page.emulateMedia({ colorScheme, reducedMotion: 'reduce' });
    const id = await app.open('More checks');
    await app.select('Shape 1');
    await check(page, 'an element with handles');
    for (const [button, title] of [['Edit text', 'Edit text'], ['Description', 'Description'], ['Position and size', 'Position and size'], ['Notes', 'Notes of the slide']] as const) {
      await page.getByRole('button', { name: button, exact: true }).click();
      await expect(page.getByRole('dialog', { name: title })).toBeVisible();
      await check(page, title);
      await page.keyboard.press('Escape');
      await expect(page.getByRole('dialog')).toHaveCount(0);
    }
    await page.getByRole('button', { name: 'Edit text' }).click();
    await page.getByRole('dialog').getByLabel('Text').fill('Mine');
    await edit(app.server, id, { op: 'setText', target: 'slide:256/shape:2', text: 'Theirs' });
    await expect(page.getByTestId('stale')).toBeVisible();
    await check(page, 'a text that changed below');
    await page.keyboard.press('Escape');
    await page.getByRole('button', { name: 'Add a slide' }).click();
    await check(page, 'the kinds of a new slide');
    await page.keyboard.press('Escape');

    await page.route('**/undo', (route) => route.continue({ postData: JSON.stringify({ ifMatchVersion: 1 }) }));
    await page.getByRole('button', { name: 'Undo', exact: true }).click();
    await expect(app.conflict).toBeVisible();
    await check(page, 'a conflict');

    await edit(app.server, id, { op: 'addShape', parent: 'slide:257', kind: 'autoShape', preset: 'rect', bounds: { x: '30cm', y: '12cm', width: '8cm', height: '3cm' } });
    await page.getByRole('tab', { name: 'Check' }).click();
    await expect(page.getByRole('button', { name: 'Fix it' }).first()).toBeVisible();
    await check(page, 'findings');
    await page.getByRole('tab', { name: 'Versions' }).click();
    await page.getByLabel('Mark this version').fill('Now');
    await page.keyboard.press('Enter');
    await expect(page.getByTestId('snapshots').getByRole('listitem')).toHaveCount(1);
    await expect(page.getByTestId('changes').getByRole('listitem')).toHaveCount(2);
    await check(page, 'versions');
    await page.setViewportSize({ width: 360, height: 740 });
    await check(page, 'versions on a phone');
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.getByTestId('snapshots').getByRole('button', { name: 'Compare' }).click();
    await expect(page.getByTestId('comparison').getByRole('img')).toHaveCount(2);
    await check(page, 'a comparison');
    await page.keyboard.press('Escape');
    await page.getByRole('button', { name: 'Restore' }).click();
    await expect(page.getByRole('dialog')).toBeVisible();
    await check(page, 'the question before a restore');
    await page.keyboard.press('Escape');

    await page.getByRole('button', { name: 'Show full screen' }).click();
    await expect(page.getByRole('dialog').getByRole('img')).toBeVisible();
    await check(page, 'the full screen');
  });
}
