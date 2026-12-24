import type { Locator, Page } from '@playwright/test';
import { expect, test, type App } from '../fixtures/app.ts';

const titleOf = (app: App, number: number) => app.card.getByLabel(`Title of slide ${number}`, { exact: true });

async function drag(page: Page, handle: Locator, target: Locator, share: number, isDropped = true): Promise<void> {
  await handle.scrollIntoViewIfNeeded();
  const from = (await handle.boundingBox())!;
  await page.mouse.move(from.x + from.width / 2, from.y + from.height / 2);
  await page.mouse.down();
  const to = (await target.boundingBox())!;
  await page.mouse.move(to.x + 40, to.y + to.height * share, { steps: 6 });
  if (isDropped) await page.mouse.up();
}

test('a plan is shaped before it is built: order, kinds, notes and new slides', async ({ app, page }) => {
  const answers: unknown[] = [];
  page.on('request', (request) => {
    if (request.url().endsWith('/agui')) answers.push(...((request.postDataJSON() as { resume?: { payload: unknown }[] }).resume ?? []).map((entry) => entry.payload));
  });
  // The list is long, and a drag needs both ends of it.
  await page.setViewportSize({ width: 1440, height: 2400 });
  await app.open('Shape', 'empty');
  await app.say('Make me a deck');
  await expect(titleOf(app, 5)).toHaveValue('Next steps');
  const rows = app.card.getByRole('listitem');

  // By pointer: slide 4 goes before slide 2. A drag that is called off changes nothing.
  await drag(page, rows.nth(3).getByTestId('grip'), rows.nth(1), 0.1);
  await expect(titleOf(app, 2)).toHaveValue('What worked, what did not');
  await expect(titleOf(app, 3)).toHaveValue('Where we stand');
  await drag(page, rows.nth(0).getByTestId('grip'), rows.nth(4), 0.9, false);
  await page.keyboard.press('Escape');
  await page.mouse.up();
  await expect(titleOf(app, 1)).toHaveValue('Q3 review');

  // By keyboard: back to its place, and the focus goes along.
  await app.card.getByRole('button', { name: 'Move slide 2 down' }).focus();
  await page.keyboard.press('Enter');
  await expect(app.card.getByRole('button', { name: 'Move slide 3 down' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(titleOf(app, 4)).toHaveValue('What worked, what did not');

  // Another kind takes the points along, and one without content is not offered.
  const kind = app.card.getByLabel('Kind of slide 2');
  await expect(kind).toHaveValue('bullets');
  await expect(kind.getByRole('option', { name: 'Chart' })).toHaveCount(0);
  await kind.selectOption('Comparison');
  await app.card.getByLabel('Heading of column 1 of slide 2').fill('Good');
  await expect(app.card.getByLabel('Points of slide 2, Good')).toHaveValue(/^Revenue grew 12%/);
  await app.card.getByLabel('Heading of column 2 of slide 2').fill('Open');
  await app.card.getByLabel('Points of slide 2, Open').fill('Hiring');

  await app.card.getByRole('button', { name: 'Add a slide after slide 2' }).click();
  await expect(titleOf(app, 3)).toBeFocused();
  await page.keyboard.type('Costs');
  await app.card.getByLabel('Points of slide 3').fill('Rent\nPeople');
  await rows.nth(2).getByText('Add notes').click();
  await app.card.getByLabel('Speaker notes of slide 3').fill('Say why');

  await app.card.getByRole('button', { name: 'Build with my changes (6 slides)' }).click();
  await expect(app.log.getByText('The deck is built.')).toBeVisible();
  await expect(app.thumbnails).toHaveCount(6);
  await expect(app.thumbnail(3)).toContainText('Costs');
  expect(answers).toMatchObject([
    {
      approved: true,
      editedArgs: {
        outline: {
          slides: [
            { kind: 'title' },
            { kind: 'comparison', left: { heading: 'Good', bullets: [{ text: 'Revenue grew 12% over last year' }, {}, {}] }, right: { heading: 'Open', bullets: [{ text: 'Hiring' }] } },
            { kind: 'bullets', title: 'Costs', bullets: [{ text: 'Rent' }, { text: 'People' }], notes: 'Say why' },
            { kind: 'chart' },
            { kind: 'twoColumn' },
            { kind: 'closing' },
          ],
        },
      },
    },
  ]);
});
