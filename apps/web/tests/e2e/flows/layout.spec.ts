import type { Page } from '@playwright/test';
import { expect, test } from '../fixtures/app.ts';

/** What sticks out of the page at the side, apart from what scrolls on its own. */
const overflow = (page: Page) =>
  page.evaluate(() => {
    const width = document.documentElement.clientWidth;
    const scrolls = (element: Element): boolean => {
      for (let at = element.parentElement; at !== null; at = at.parentElement) if (getComputedStyle(at).overflowX !== 'visible') return true;
      return false;
    };
    const wide = [...document.querySelectorAll('body *')].filter((element) => {
      const box = element.getBoundingClientRect();
      return box.width > 1 && (box.right > width + 1 || box.left < -1) && !scrolls(element);
    });
    return { page: document.documentElement.scrollWidth - width, elements: wide.map((element) => `${element.tagName}.${element.className} ${element.textContent?.slice(0, 40)}`) };
  });

for (const colorScheme of ['light', 'dark'] as const) {
  test(`every view fits from 320 to 1920 pixels (${colorScheme})`, async ({ app, page }) => {
    test.setTimeout(120_000);
    await page.emulateMedia({ colorScheme, reducedMotion: 'reduce' });
    const sizes = [320, 360, 768, 1920].map((width) => ({ width, height: width < 700 ? 740 : 1000 }));
    const check = async () => {
      for (const size of sizes) {
        await page.setViewportSize(size);
        expect(await overflow(page), `at ${size.width} pixels`).toEqual({ page: 0, elements: [] });
      }
    };
    await app.open('A deck with quite a long name that has to go somewhere on a phone');
    await page.getByText(/^Elements/).click();
    await app.say('What would you change?');
    await expect(app.status).toContainText('Done');
    await check();
    await app.say('Delete the last slide');
    await expect(app.card.getByRole('button', { name: 'Approve' })).toBeVisible();
    await check();
    await page.getByRole('button', { name: 'Export' }).click();
    await check();
    await page.keyboard.press('Escape');
    await page.getByRole('link', { name: 'All decks' }).click();
    await expect(page.getByRole('heading', { name: 'Decks', exact: true })).toBeVisible();
    await check();
    await page.getByRole('button', { name: 'New deck' }).click();
    await check();
    expect(await page.evaluate(() => matchMedia('(prefers-color-scheme: dark)').matches)).toBe(colorScheme === 'dark');
    const background = await page.evaluate(() => getComputedStyle(document.body).backgroundColor);
    expect(background).toBe(colorScheme === 'dark' ? 'rgb(20, 23, 21)' : 'rgb(243, 244, 241)');
  });
}

test('panels lie side by side on a desktop and below each other on a phone', async ({ app, page }) => {
  await app.open('Panels');
  const boxes = async () => {
    const [canvas, chat] = await Promise.all([app.canvas.boundingBox(), page.getByRole('heading', { name: 'Conversation' }).boundingBox()]);
    return { canvas: canvas!, chat: chat! };
  };
  const wide = await boxes();
  expect(wide.chat.x).toBeGreaterThan(wide.canvas.x + wide.canvas.width);
  await page.setViewportSize({ width: 360, height: 740 });
  const narrow = await boxes();
  expect(narrow.chat.y).toBeGreaterThan(narrow.canvas.y + narrow.canvas.height);
  expect(narrow.canvas.width).toBeGreaterThan(300);
});

test('a dialog keeps the focus and gives it back', async ({ app, page }) => {
  await app.signIn();
  const button = page.getByRole('button', { name: 'New deck' });
  await button.click();
  const dialog = page.getByRole('dialog');
  for (let i = 0; i < 12; i++) {
    await page.keyboard.press('Tab');
    const isOutside = await page.evaluate(() => document.activeElement !== document.body && document.activeElement?.closest('dialog') === null);
    expect(isOutside).toBe(false);
  }
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await expect(button).toBeFocused();
});
