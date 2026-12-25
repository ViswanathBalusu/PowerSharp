import type { Locator, Page } from '@playwright/test';
import { expect, tabKey, test } from '../fixtures/app.ts';
import { edit } from '../../support/deck.ts';

/** The control with the focus when nobody sees it: it is outside the window or scrolled away in the area around it. Null when it is in sight. */
const outOfSight = (page: Page): Promise<string | null> =>
  page.evaluate(async () => {
    // WebKit scrolls to a control in a task of its own after it has given it the focus. What counts is the frame that a person sees after the key.
    await new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve)));
    const element = document.activeElement;
    if (element === null || element === document.body) return null;
    const box = element.getBoundingClientRect();
    let [left, top, right, bottom] = [0, 0, innerWidth, innerHeight];
    for (let area = element.parentElement; area !== null && area !== document.body; area = area.parentElement) {
      if (!/auto|scroll/.test(getComputedStyle(area).overflowY)) continue;
      const frame = area.getBoundingClientRect();
      [left, top, right, bottom] = [Math.max(left, frame.left), Math.max(top, frame.top), Math.min(right, frame.right), Math.min(bottom, frame.bottom)];
    }
    const inSight = box.bottom > top && box.right > left && box.top < bottom && box.left < right;
    return inSight ? null : `${element.tagName}.${element.className} ${element.textContent?.slice(0, 40)}`;
  });

/** Goes on with the key for the next control until the wanted one has the focus, and checks on the way that the focus is always in sight. */
async function reach(page: Page, target: Locator, key: string, most = 80): Promise<void> {
  await target.waitFor();
  for (let i = 0; i < most; i++) {
    const isThere = await target.evaluate((element) => element === document.activeElement);
    if (isThere) return;
    await page.keyboard.press(key);
    expect(await outOfSight(page), 'a control with the focus that nobody sees').toBeNull();
  }
  throw new Error(`The keyboard does not reach ${target.toString()}.`);
}

test('the whole journey works with the keyboard alone', async ({ app, page, browserName }) => {
  test.setTimeout(180_000);
  const tab = tabKey(browserName);
  const back = tab.replace('Tab', 'Shift+Tab');
  const press = async (target: Locator, key = 'Enter', direction = tab) => {
    await reach(page, target, direction);
    await page.keyboard.press(key);
  };
  await app.signIn();

  await press(page.getByRole('button', { name: 'New deck' }));
  await reach(page, page.getByRole('dialog').getByLabel('Name'), tab);
  await page.keyboard.type('By hand');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { name: 'By hand' })).toBeVisible();

  await reach(page, app.composer, tab);
  await page.keyboard.type('Make me a deck');
  await page.keyboard.press('Enter');
  await expect(app.card.getByRole('button', { name: /^Build/ })).toBeVisible();

  // Reorders the outline: the focus goes along, so the same key moves the slide on.
  await reach(page, app.card.getByRole('button', { name: 'Move slide 4 up' }), back);
  await page.keyboard.press('Enter');
  await expect(app.card.getByRole('button', { name: 'Move slide 3 up' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(app.card.getByRole('button', { name: 'Move slide 2 up' })).toBeFocused();
  await expect(app.card.getByLabel('Title of slide 2')).toHaveValue('What worked, what did not');
  await press(app.card.getByRole('button', { name: /^Build/ }));
  await expect(app.log.getByText('The deck is built.')).toBeVisible();
  await expect(app.thumbnails).toHaveCount(5);

  // Goes to a slide and selects an element on it.
  await reach(page, page.getByRole('navigation', { name: 'Slides' }).locator('[aria-current="true"]'), back);
  await page.keyboard.press('Home');
  await page.keyboard.press('ArrowDown');
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide 2/);
  await press(page.locator('summary', { hasText: 'Elements' }));
  await press(page.getByRole('list', { name: 'Elements of the slide' }).getByRole('button').first(), 'Space');
  await expect(page.getByTestId('selected')).toHaveCount(1);
  await reach(page, app.composer, tab);
  await page.keyboard.type('Make this shorter');
  await page.keyboard.press('Enter');
  await expect(app.thumbnail(2)).toContainText('Q3 in one line');
  await expect(app.status).toContainText('Done');

  await reach(page, app.composer, tab);
  await page.keyboard.type('Delete the last slide');
  await page.keyboard.press('Enter');
  await press(app.card.getByRole('button', { name: 'Approve' }), 'Enter', back);
  await expect(app.thumbnails).toHaveCount(4);
  await expect(app.status).toContainText('Done');
  await press(page.getByRole('button', { name: 'Undo' }), 'Enter', back);
  await expect(app.thumbnails).toHaveCount(5);

  await press(page.getByRole('button', { name: 'Export' }), 'Enter');
  const dialog = page.getByRole('dialog', { name: 'Export' });
  await press(dialog.getByRole('button', { name: 'Export' }));
  const download = dialog.getByRole('button', { name: 'Download By hand.pdf' });
  await reach(page, download, tab);
  await Promise.all([page.waitForEvent('download'), page.keyboard.press('Enter')]);
  await page.keyboard.press('Escape');
  await expect(page.getByRole('button', { name: 'Export' })).toBeFocused();
});

test('questions are answered, and decks are renamed and deleted, with the keyboard alone', async ({ app, page, browserName }) => {
  test.setTimeout(180_000);
  const tab = tabKey(browserName);
  const back = tab.replace('Tab', 'Shift+Tab');
  const press = async (target: Locator, key = 'Enter', direction = tab) => {
    await reach(page, target, direction);
    await page.keyboard.press(key);
  };
  const say = async (text: string) => {
    await reach(page, app.composer, tab);
    await page.keyboard.type(text);
    await page.keyboard.press('Enter');
  };
  await app.open('Questions');

  await say('Ask me');
  await reach(page, app.card.getByLabel('Speaker'), back);
  await page.keyboard.type('Ada');
  await reach(page, app.card.getByLabel('Length in minutes'), tab);
  await page.keyboard.type('20');
  await press(app.card.getByLabel('Print a handout'), 'Space');
  await expect(app.card.getByLabel('Print a handout')).toBeChecked();
  await press(app.card.getByRole('button', { name: 'Answer' }));
  await expect(app.log.getByText('Thank you, I have what I need.')).toBeVisible();
  await expect(app.status).toContainText('Done');

  await say('Who is it for?');
  await press(app.card.getByRole('button', { name: 'The board' }), 'Enter', back);
  await expect(app.log.getByText('Then I keep it to the numbers.')).toBeVisible();
  await expect(app.status).toContainText('Done');

  // Looks at the picture of an approval, comes back to where it was, and declines with a reason.
  await say('Delete the last slide');
  const preview = app.card.getByRole('button', { name: 'Enlarge: Slide 5, before' });
  await press(preview, 'Enter', back);
  await expect(page.getByRole('dialog')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(preview).toBeFocused();
  await press(app.card.getByRole('button', { name: 'Decline…' }));
  await reach(page, app.card.getByRole('textbox'), tab);
  await page.keyboard.type('It stays');
  await press(app.card.getByRole('button', { name: 'Decline', exact: true }));
  await expect(app.log.getByText('I left the slide where it is.')).toBeVisible();
  await expect(app.thumbnails).toHaveCount(5);

  await press(page.getByRole('link', { name: 'All decks' }), 'Enter', back);
  await press(page.getByRole('button', { name: 'Rename Questions' }));
  const name = page.getByRole('dialog').getByLabel('Name');
  await reach(page, name, tab);
  // The old name is selected, so typing replaces it.
  await page.keyboard.type('Questions answered');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('link', { name: 'Questions answered' })).toBeVisible();
  await press(page.getByRole('button', { name: 'Delete Questions answered' }));
  await press(page.getByRole('dialog').getByRole('button', { name: 'Delete the deck' }));
  await expect(page.getByRole('link', { name: 'Questions answered' })).toHaveCount(0);
  // The focus is not lost with the deck that is gone.
  await expect(page.getByRole('button', { name: 'New deck' })).toBeFocused();
});

test('quick edits, the check and the versions work with the keyboard alone', async ({ app, page, browserName }) => {
  test.setTimeout(180_000);
  const tab = tabKey(browserName);
  const back = tab.replace('Tab', 'Shift+Tab');
  const press = async (target: Locator, key = 'Enter', direction = tab) => {
    await reach(page, target, direction);
    await page.keyboard.press(key);
  };
  const id = await app.open('All by hand');
  await edit(app.server, id, { op: 'addShape', parent: 'slide:257', kind: 'autoShape', preset: 'rect', bounds: { x: '30cm', y: '12cm', width: '8cm', height: '3cm' } });
  const batches = app.batches();

  // Selects an element, moves it with the arrow keys and writes its text.
  await press(page.locator('summary', { hasText: 'Elements' }));
  await press(page.getByRole('list', { name: 'Elements of the slide' }).getByRole('button').first(), 'Space');
  await reach(page, page.getByTestId('move'), back);
  await page.keyboard.press('ArrowRight');
  await expect.poll(() => batches.length).toBe(1);
  await expect(page.getByRole('button', { name: 'Edit text' })).toBeEnabled();
  // Enter opens the numbers, and the focus comes back.
  await page.keyboard.press('Enter');
  const place = page.getByRole('dialog', { name: 'Position and size' });
  await reach(page, place.getByLabel('Width (cm)'), tab);
  await page.keyboard.press('Escape');
  await expect(place).toBeHidden();
  await expect(page.getByTestId('move')).toBeFocused();
  await press(page.getByRole('button', { name: 'Edit text' }));
  await expect(page.getByRole('dialog', { name: 'Edit text' }).getByLabel('Text')).toBeFocused();
  await page.keyboard.press('ControlOrMeta+A');
  await page.keyboard.type('Typed');
  await press(page.getByRole('dialog').getByRole('button', { name: 'Save' }));
  await expect(app.thumbnail(1)).toContainText('Typed');

  // Takes a slide along, adds one and deletes it.
  await reach(page, page.getByRole('navigation', { name: 'Slides' }).locator('[aria-current="true"]'), back);
  await page.keyboard.press('Alt+ArrowDown');
  await expect(app.thumbnail(2)).toContainText('Typed');
  await expect(app.thumbnail(2)).toBeFocused();
  await press(page.getByRole('button', { name: 'Add a slide' }), 'Enter', back);
  await press(page.getByRole('dialog').getByRole('button', { name: 'Bullets' }));
  await expect(app.thumbnails).toHaveCount(6);
  await reach(page, page.getByRole('navigation', { name: 'Slides' }).locator('[aria-current="true"]'), tab);
  await page.keyboard.press('Delete');
  await expect(app.thumbnails).toHaveCount(5);
  await expect(page.getByRole('navigation', { name: 'Slides' }).locator('[aria-current="true"]')).toBeFocused();

  // The arrow keys go through the tabs.
  await reach(page, page.getByRole('tab', { name: 'Conversation' }), tab);
  await page.keyboard.press('ArrowRight');
  await expect(page.getByRole('tab', { name: 'Check' })).toBeFocused();
  await press(page.getByRole('button', { name: /^Select/ }).first());
  await expect(page.getByTestId('selected')).toHaveCount(1);
  await reach(page, page.getByRole('tab', { name: 'Check' }), back);
  await page.keyboard.press('End');
  await expect(page.getByRole('tab', { name: 'Versions' })).toHaveAttribute('aria-selected', 'true');
  await reach(page, page.getByLabel('Mark this version'), tab);
  await page.keyboard.type('By hand');
  await page.keyboard.press('Enter');
  await press(page.getByTestId('snapshots').getByRole('button', { name: 'Compare' }));
  await expect(page.getByTestId('comparison').getByRole('img')).toHaveCount(2);
  await page.keyboard.press('Escape');
  await press(page.getByTestId('changes').getByRole('button', { name: 'Undo up to here' }).last());
  await expect(app.thumbnail(1)).toContainText('Q3 review');
  await press(page.getByTestId('snapshots').getByRole('button', { name: 'Restore' }), 'Enter', back);
  await press(page.getByRole('dialog').getByRole('button', { name: 'Restore it' }));
  await expect(app.thumbnail(2)).toContainText('Typed');
});

test('the control with the focus stays in sight while the conversation grows', async ({ app, page, browserName }) => {
  const back = tabKey(browserName).replace('Tab', 'Shift+Tab');
  await app.open('In sight', 'empty');

  // The question is still being loaded when its button gets the focus. Then it grows by more than the conversation is high.
  let release = () => {};
  const released = new Promise<void>((resolve) => (release = resolve));
  await page.route('**/interactions/*', async (route) => {
    await released;
    await route.continue();
  });
  await app.say('Make me a deck');
  const cancel = app.card.getByRole('button', { name: 'Cancel this request' });
  await expect(cancel).toBeEnabled();
  await reach(page, cancel, back);
  release();
  await expect(app.card.getByRole('button', { name: /^Build/ })).toBeVisible();
  await expect(cancel).toBeFocused();
  expect(await outOfSight(page), 'the button of a question that has just been loaded').toBeNull();
  await page.keyboard.press('Enter');
  await expect(app.log.getByText('I built nothing.')).toBeVisible();
  await expect(app.status).toContainText('Done');

  // The focus is on a step of the last answer while the next one grows below it.
  await app.say('Give me a long answer');
  await reach(page, app.log.locator('summary').last(), back);
  await expect(app.log.getByText('Sentence 60 of a long answer.')).toBeAttached({ timeout: 30_000 });
  await expect(app.log.locator('summary').last()).toBeFocused();
  expect(await outOfSight(page), 'a step above an answer that grows').toBeNull();
});
