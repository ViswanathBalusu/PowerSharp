import { AxeBuilder } from '@axe-core/playwright';
import type { Page } from '@playwright/test';
import { expect, test } from '../fixtures/app.ts';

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
}
