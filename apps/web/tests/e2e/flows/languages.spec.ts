import type { Page } from '@playwright/test';
import { expect, test } from '../fixtures/app.ts';
import { overflow } from '../fixtures/overflow.ts';

/** The texts of the app that no catalog has: in the pseudo-locale every text of a catalog has brackets. What comes from the server or a person is left out. */
const plain = (page: Page) =>
  page.evaluate(() => {
    const foreign = 'bdi, pre, .code, .markdown, option, [data-testid=live-region], h1[dir], a[dir], h3[dir], .message, .name, .answer, textarea, input';
    const found: string[] = [];
    const look = (text: string | null, element: Element) => {
      if (text !== null && /\p{L}{2}/u.test(text) && !text.includes('[') && element.closest(foreign) === null) found.push(text.trim());
    };
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    while (walker.nextNode()) look(walker.currentNode.textContent, walker.currentNode.parentElement!);
    for (const element of document.querySelectorAll('[aria-label], [title], [placeholder]')) for (const name of ['aria-label', 'title', 'placeholder']) look(element.getAttribute(name), element);
    return found;
  });

/** The languages that the browser says. WebKit takes only the locales it knows, so the option `locale` does not do. */
const speak = (page: Page, locale: string) =>
  page.addInitScript((language) => Object.defineProperty(navigator, 'languages', { get: () => [language] }), locale);

test.describe('with longer texts', () => {
  test.beforeEach(({ page }) => speak(page, 'en-XA'));

  test('every text comes from the catalog and has room', async ({ app, page }) => {
    const check = async () => {
      expect(await plain(page)).toEqual([]);
      for (const width of [360, 768, 1440]) {
        await page.setViewportSize({ width, height: 900 });
        expect(await overflow(page), `at ${width} pixels`).toEqual({ page: 0, elements: [] });
      }
    };
    await page.goto(app.server.origin);
    await expect(page.getByText('[').first()).toBeVisible();
    await check();
    const id = await app.open('1234', 'sample');
    expect(await page.evaluate(() => [document.documentElement.lang, document.documentElement.dir])).toEqual(['en-XA', 'ltr']);
    await expect(page.locator('nav ol > li')).toHaveCount(5);
    await check();
    for (const tab of await page.getByRole('tab').all()) {
      await tab.click();
      await check();
    }
    await page.locator('details [aria-pressed]').first().evaluate((element: HTMLElement) => element.click());
    await expect(page.getByTestId('handles')).toBeVisible();
    await check();
    await page.getByTestId('open-export').click();
    await expect(page.getByRole('dialog')).toBeVisible();
    await check();
    await page.keyboard.press('Escape');
    await page.getByRole('tab').first().click();
    for (let command = 0; command < 6; command++) {
      await page.getByTestId('open-commands').click();
      await expect(page.getByRole('dialog').getByRole('listitem')).toHaveCount(6);
      if (command === 0) await check();
      await page.getByRole('dialog').getByRole('listitem').nth(command).getByRole('button').click();
      await check();
      await page.keyboard.press('Escape');
    }
    await page.goto(`${app.server.origin}/#/`);
    await expect(page.locator(`a[href="#/w/${id}"]`)).toBeVisible();
    await check();
  });
});

test.describe('from right to left', () => {
  test.beforeEach(({ page }) => speak(page, 'ar-XB'));

  test('the page is turned around, and the slide is not', async ({ app, page }) => {
    await app.open('4321');
    expect(await page.evaluate(() => [document.documentElement.lang, document.documentElement.dir])).toEqual(['ar-XB', 'rtl']);
    const boxOf = async (selector: string) => (await page.locator(selector).boundingBox())!;
    const [strip, canvas, chat] = [await boxOf('main .strip'), await boxOf('main .canvas'), await boxOf('main .chat')];
    expect(strip.x).toBeGreaterThan(canvas.x);
    expect(canvas.x).toBeGreaterThan(chat.x);
    for (const width of [320, 768, 1440]) {
      await page.setViewportSize({ width, height: 900 });
      expect(await overflow(page), `at ${width} pixels`).toEqual({ page: 0, elements: [] });
    }

    // The outline of an element lies where the element is.
    await app.mapOf(256);
    await page.locator('summary').first().click();
    await page.locator('details [aria-pressed]').first().click();
    const ref = await page.getByTestId('selected').getAttribute('data-ref');
    const map = await page.evaluate(
      () => new Promise<{ x: number; width: number }>((resolve) => {
        const slide = document.querySelector('[data-testid=canvas]')!.getBoundingClientRect();
        const box = document.querySelector('[data-testid=selected]')!.getBoundingClientRect();
        resolve({ x: (box.left - slide.left) / slide.width, width: box.width / slide.width });
      }),
    );
    expect(ref).toMatch(/^slide:256\/shape:/);
    expect(map.x).toBeGreaterThanOrEqual(0);
    expect(map.x + map.width).toBeLessThanOrEqual(1.001);

    // The strip lies below the slide here and runs from the right, so the left arrow key goes on.
    await page.setViewportSize({ width: 1000, height: 900 });
    await app.thumbnail(1).focus();
    await page.keyboard.press('ArrowLeft');
    await expect(app.thumbnail(2)).toHaveAttribute('aria-current', 'true');
    await expect(app.thumbnail(2)).toBeFocused();
    const [first, second] = [(await app.thumbnail(1).boundingBox())!, (await app.thumbnail(2).boundingBox())!];
    expect(second.x).toBeLessThan(first.x);
  });
});
