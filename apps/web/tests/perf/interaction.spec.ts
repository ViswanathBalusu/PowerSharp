import type { Page } from '@playwright/test';
import { expect, test } from '../e2e/fixtures/app.ts';

// NFR-AGT-008. Each time is measured in the page, from the event of the person to the frame that has the answer, so the way from the test to the browser is not in it.
const FEEDBACK = 100;
const LARGEST_PAINT = 2_000;
const ROUNDS = 10;

/** Measures from the next click to the first frame in which the page fits. */
async function afterClick(page: Page, fits: string, click: () => Promise<void>): Promise<number> {
  await page.evaluate((condition) => {
    // The policy of the page allows no text as code, so the conditions are here by name.
    const conditions: Record<string, () => boolean> = {
      selected: () => document.querySelector('[data-testid="selected"]') !== null,
      drawn: () => {
        const image = document.querySelector<HTMLImageElement>('[data-testid="canvas"] img');
        const button = document.querySelector('nav button[aria-current="true"] .number');
        return image !== null && image.complete && image.naturalWidth > 0 && image.alt.startsWith(`Slide ${button?.textContent}:`);
      },
    };
    const target = window as unknown as { measured: Promise<number> };
    target.measured = new Promise((resolve) => {
      window.addEventListener(
        'click',
        (event) => {
          const look = (now: number) => (conditions[condition]!() ? resolve(now - event.timeStamp) : requestAnimationFrame(look));
          requestAnimationFrame(look);
        },
        { capture: true, once: true },
      );
    });
  }, fits);
  await click();
  return page.evaluate(() => (window as unknown as { measured: Promise<number> }).measured);
}

test('an element is shown as selected within 100 ms of the click', async ({ app, page }) => {
  await app.open('Fast selection');
  await app.thumbnail(2).click();
  await app.mapOf(257);
  const box = (await app.canvas.boundingBox())!;
  const times: number[] = [];
  for (let i = 0; i < ROUNDS; i++) {
    await app.canvas.focus().catch(() => undefined);
    await page.keyboard.press('Escape');
    await app.canvas.click({ position: { x: box.width - 3, y: box.height - 3 } });
    await expect(page.getByTestId('selected')).toHaveCount(0);
    times.push(await afterClick(page, 'selected', () => app.canvas.click({ position: { x: box.width / 3, y: box.height * 0.14 } })));
  }
  console.log(`Selection: ${times.map((time) => time.toFixed(0)).join(', ')} ms`);
  expect(Math.max(...times)).toBeLessThan(FEEDBACK);
});

test('a slide that is opened shows its small picture at once, however long the large one takes', async ({ app, page }) => {
  await app.open('Fast switch');
  for (let number = 1; number <= 5; number++) await expect(app.thumbnail(number).locator('img')).toBeVisible();
  // The large pictures come late, so what is on the slide before is the small one.
  await page.route('**/image?*', async (route) => {
    if (Number(new URL(route.request().url()).searchParams.get('width')) >= 500) await new Promise((resolve) => setTimeout(resolve, 1_000));
    await route.continue().catch(() => undefined);
  });
  const times: number[] = [];
  for (const number of [2, 3, 4, 5]) times.push(await afterClick(page, 'drawn', () => app.thumbnail(number).click()));
  console.log(`Switch: ${times.map((time) => time.toFixed(0)).join(', ')} ms`);
  expect(Math.max(...times)).toBeLessThan(FEEDBACK);
  await page.unrouteAll({ behavior: 'ignoreErrors' });
});

test('the largest part of the page is there within 2 s', async ({ app, page }) => {
  await app.open('Fast start');
  // The deck again, with nothing in memory but what a browser keeps between two visits of a page.
  await page.reload();
  await app.mapOf(256);
  await expect(app.canvas.locator('img')).toBeVisible();
  const time = await page.evaluate(
    () =>
      new Promise<number>((resolve) => {
        new PerformanceObserver((list) => resolve(list.getEntries().at(-1)!.startTime)).observe({ type: 'largest-contentful-paint', buffered: true });
      }),
  );
  console.log(`Largest Contentful Paint: ${time.toFixed(0)} ms`);
  expect(time).toBeLessThan(LARGEST_PAINT);
});
