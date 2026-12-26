import type { Page } from '@playwright/test';
import { expect, test } from '../fixtures/app.ts';

/** The answers that the page sends. */
function answersOf(page: Page): unknown[] {
  const answers: unknown[] = [];
  page.on('request', (request) => {
    if (!request.url().endsWith('/agui')) return;
    const { resume } = request.postDataJSON() as { resume?: { interruptId: string }[] };
    resume?.forEach(({ interruptId: _, ...rest }) => answers.push(rest));
  });
  return answers;
}

test('an outline is edited, moved and shortened before it is built', async ({ app, page }) => {
  const answers = answersOf(page);
  await app.open('Outline', 'empty');
  await app.say('Make me a deck');
  await app.card.getByRole('button', { name: 'Move slide 4 up' }).click();
  await expect(app.card.getByLabel('Title of slide 3')).toHaveValue('What worked, what did not');
  // The focus goes along with the slide.
  await expect(app.card.getByRole('button', { name: 'Move slide 3 up' })).toBeFocused();
  await app.card.getByLabel('Points of slide 2').fill('Revenue grew 12%\n  Mostly in Europe\nChurn is down');
  await app.card.getByRole('button', { name: 'Remove slide 5' }).click();
  await app.card.getByRole('button', { name: 'Build with my changes (4 slides)' }).click();
  await expect(app.log.getByText('The deck is built.')).toBeVisible();
  await expect(app.thumbnails).toHaveCount(4);
  await expect(app.thumbnail(3)).toContainText('What worked');
  await expect(app.thumbnail(4)).toContainText('Revenue by quarter');
  expect(answers).toMatchObject([
    {
      status: 'resolved',
      payload: {
        approved: true,
        editedArgs: {
          outline: {
            title: 'Q3 review',
            slides: [
              { kind: 'title', subtitle: 'Results and next steps' },
              { bullets: [{ text: 'Revenue grew 12%', items: [{ text: 'Mostly in Europe' }] }, { text: 'Churn is down' }] },
              { kind: 'twoColumn', left: { heading: 'Worked' } },
              { kind: 'chart', chart: { type: 'clusteredColumn' } },
            ],
          },
        },
      },
    },
  ]);
});

test('an outline that is declined builds nothing', async ({ app, page }) => {
  const answers = answersOf(page);
  await app.open('Decline', 'empty');
  await app.say('Make me a deck');
  await app.card.getByRole('button', { name: 'Decline…' }).click();
  await app.card.getByLabel('What should be different?').fill('Only three slides');
  await app.card.getByRole('button', { name: 'Decline', exact: true }).click();
  await expect(app.log.getByText('I built nothing.')).toBeVisible();
  await expect(app.log.getByText('You declined this. “Only three slides”')).toBeVisible();
  await expect(app.thumbnails).toHaveCount(0);
  expect(answers).toEqual([{ status: 'resolved', payload: { approved: false, comment: 'Only three slides' } }]);
});

test('an approval shows what will change, before and after', async ({ app, page }) => {
  await app.open('Approval');
  await app.say('Delete the last slide');
  await expect(app.card.getByText('The agent says why:')).toBeVisible();
  await expect(app.card.getByText('The last slide repeats the title, so I would remove it.')).toBeVisible();
  await expect(app.card.getByText('Slide 5 goes away')).toBeVisible();
  const preview = app.card.getByRole('button', { name: 'Enlarge: Slide 5, before' });
  await expect(preview.locator('img')).toHaveAttribute('src', /^blob:/);
  await preview.click();
  const dialog = page.getByRole('dialog', { name: 'Slide 5, before' });
  await expect(dialog.getByRole('img')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await expect(preview).toBeFocused();
  // While a question is open, no other message goes out.
  await app.say('Something else');
  await expect(app.composer).toHaveValue('Something else');
  await app.card.getByRole('button', { name: 'Decline…' }).click();
  await app.card.getByRole('button', { name: 'Decline', exact: true }).click();
  await expect(app.log.getByText('I left the slide where it is.')).toBeVisible();
  await expect(app.thumbnails).toHaveCount(5);
});

test('a question is still there after a reload, and can be cancelled', async ({ app, page }) => {
  const answers = answersOf(page);
  await app.open('Cancel');
  await app.say('Who is it for?');
  await expect(app.card.getByRole('button', { name: 'The board' })).toBeVisible();
  await page.reload();
  await expect(app.card.getByRole('button', { name: 'The board' })).toBeVisible();
  await app.card.getByRole('button', { name: 'Cancel this request' }).click();
  await expect(app.card).toHaveCount(0);
  await expect(app.log.getByText('You cancelled this.')).toBeVisible();
  expect(answers).toEqual([{ status: 'cancelled' }]);
});

test('a choice is answered with one button', async ({ app, page }) => {
  const answers = answersOf(page);
  await app.open('Choice');
  await app.say('Who is it for?');
  await app.card.getByRole('button', { name: 'The board' }).click();
  await expect(app.log.getByText('Then I keep it to the numbers.')).toBeVisible();
  expect(answers).toEqual([{ status: 'resolved', payload: { choice: 'board' } }]);
});

test('a form asks for what is missing before it is sent', async ({ app, page }) => {
  const answers = answersOf(page);
  await app.open('Form');
  await app.say('Ask me');
  await expect(app.card.getByText('I need this for the first slide.')).toBeVisible();
  await app.card.getByLabel('Length in minutes').fill('soon');
  await app.card.getByRole('button', { name: 'Answer' }).click();
  await expect(app.card.getByText('Fill this in.')).toBeVisible();
  await expect(app.card.getByText('Enter a number.')).toBeVisible();
  await expect(app.card.getByLabel('Speaker')).toBeFocused();
  expect(answers).toEqual([]);
  await app.card.getByLabel('Speaker').fill('Ada');
  await app.card.getByLabel('Length in minutes').fill('20');
  await app.card.getByLabel('Tone').selectOption('Relaxed');
  await app.card.getByLabel('Print a handout').check();
  await app.card.getByRole('button', { name: 'Answer' }).click();
  await expect(app.log.getByText('Thank you, I have what I need.')).toBeVisible();
  expect(answers).toEqual([{ status: 'resolved', payload: { speaker: 'Ada', minutes: 20, tone: 'Relaxed', handout: true } }]);
});

test('the time to answer runs out in sight', async ({ app, page }) => {
  await page.clock.install();
  await app.open('Expiry');
  await app.say('Who is it for?');
  await expect(app.card.getByTestId('expiry')).toHaveText(/^\d+ min left to answer$/);
  await page.clock.fastForward('28:45');
  await expect(app.card.getByTestId('expiry')).toHaveText(/^(1 min|\d\d s) left to answer$/);
  await page.clock.fastForward('02:00');
  await expect(app.card.getByTestId('expiry')).toHaveText('The time to answer is over');
  await expect(app.card.getByRole('button', { name: 'The board' })).toBeDisabled();
});

test('a question of a kind that the app does not know shows the plain text of its surface', async ({ app, page }) => {
  const answers = answersOf(page);
  // What a later server would send: another kind, and everything else as this one does.
  await page.route('**/interactions/*', async (route) => {
    const response = await route.fetch();
    await route.fulfill({ response, json: { ...((await response.json()) as object), kind: 'poll', payload: { type: 'poll' } } });
  });
  await app.open('Unknown kind');
  await app.say('Who is it for?');
  await expect(app.card.getByTestId('unknown-kind')).toBeVisible();
  await expect(app.card.getByTestId('surface-text')).toHaveText('- The board\n- The team');
  // The text came with the stream, so a page that is loaded again does without it.
  await page.reload();
  await expect(app.card.getByTestId('unknown-kind')).toBeVisible();
  await expect(app.card.getByTestId('surface-text')).toHaveCount(0);
  await app.card.getByLabel('choice').selectOption('board');
  await app.card.getByRole('button', { name: 'Answer' }).click();
  await expect(app.log.getByText('Then I keep it to the numbers.')).toBeVisible();
  expect(answers).toEqual([{ status: 'resolved', payload: { choice: 'board' } }]);
});
