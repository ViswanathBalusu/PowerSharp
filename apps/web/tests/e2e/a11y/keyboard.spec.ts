import type { Locator, Page } from '@playwright/test';
import { expect, tabKey, test } from '../fixtures/app.ts';

/** Goes on with the key for the next control until the wanted one has the focus, and checks on the way that the focus is always in sight. */
async function reach(page: Page, target: Locator, key: string, most = 80): Promise<void> {
  await target.waitFor();
  for (let i = 0; i < most; i++) {
    const isThere = await target.evaluate((element) => element === document.activeElement);
    if (isThere) return;
    await page.keyboard.press(key);
    const hidden = await page.evaluate(() => {
      const element = document.activeElement;
      if (element === null || element === document.body) return null;
      const box = element.getBoundingClientRect();
      const inSight = box.bottom > 0 && box.right > 0 && box.top < innerHeight && box.left < innerWidth;
      return inSight ? null : `${element.tagName}.${element.className} ${element.textContent?.slice(0, 40)}`;
    });
    expect(hidden, 'a control with the focus that nobody sees').toBeNull();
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
  await reach(page, page.getByRole('button', { name: 'New deck' }), tab);
});
