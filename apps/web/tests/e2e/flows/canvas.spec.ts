import { expect, test } from '../fixtures/app.ts';
import { call } from '../../support/deck.ts';

test('a pointer selects the topmost element and goes down with each click', async ({ app, page }) => {
  const id = await app.open('Pointer');
  await app.thumbnail(3).click();
  await app.mapOf(258);
  const map = (await (await call(app.server, `/api/v1/workspaces/${id}/slides/258/hitmap?width=1280&height=720&scope=topLevel`)).json()) as {
    entries: { ref: string; bounds: { x: number; y: number; width: number; height: number } }[];
  };
  const box = (await app.canvas.boundingBox())!;
  const point = (x: number, y: number) => ({ position: { x: (x * box.width) / 1280, y: (y * box.height) / 720 } });
  for (const entry of map.entries) {
    const { bounds } = entry;
    const x = bounds.x + bounds.width / 2;
    const y = bounds.y + bounds.height / 2;
    const under = map.entries.filter(({ bounds: b }) => x >= b.x && x < b.x + b.width && y >= b.y && y < b.y + b.height).reverse();
    await page.keyboard.press('Escape');
    for (const expected of [...under, under[0]!]) {
      await app.canvas.click(point(x, y));
      await expect(page.getByTestId('selected')).toHaveAttribute('data-ref', expected.ref);
    }
    await app.canvas.click(point(1278, 718));
  }
  // The outline lies on the element.
  const [first] = map.entries;
  await page.getByText(/^Elements/).click();
  await page.getByRole('list', { name: 'Elements of the slide' }).getByRole('button').first().click();
  const now = (await app.canvas.boundingBox())!;
  const outline = (await page.getByTestId('selected').boundingBox())!;
  expect(outline.x - now.x).toBeCloseTo((first!.bounds.x * now.width) / 1280, 0);
  expect(outline.width).toBeCloseTo((first!.bounds.width * now.width) / 1280, 0);
});

test('a slide that is opened shows its own small picture until the large one is there', async ({ app, page }) => {
  await app.open('Stand-in');
  await expect(app.thumbnail(4).locator('img')).toBeVisible();
  const large = Promise.withResolvers<void>();
  await page.route(/\/slides\/259\/image\?/, async (route) => {
    if (Number(new URL(route.request().url()).searchParams.get('width')) >= 500) await large.promise;
    await route.continue();
  });
  const small = await app.thumbnail(4).locator('img').getAttribute('src');
  await app.thumbnail(4).click();
  const image = app.canvas.locator('img');
  await expect(image).toHaveAttribute('alt', /^Slide 4: /);
  await expect(image).toHaveAttribute('src', small!);
  large.resolve();
  await expect(image).not.toHaveAttribute('src', small!);
  await expect(image).toHaveAttribute('alt', /^Slide 4: /);
});

test('the picture has the pixels of the screen, and comes anew only for another size or rev', async ({ app, page }) => {
  const images: URL[] = [];
  page.on('request', (request) => {
    if (request.url().includes('/image?')) images.push(new URL(request.url()));
  });
  await app.open('Pixels');
  await expect(app.thumbnail(5).locator('img')).toBeVisible();
  await expect(app.canvas.locator('img')).toBeVisible();
  const box = (await app.canvas.boundingBox())!;
  const canvasOf = (slide: number) => images.filter((url) => url.pathname.includes(`/slides/${slide}/`) && Number(url.searchParams.get('width')) >= 500);
  const thumbsOf = (slide: number) => images.filter((url) => url.pathname.includes(`/slides/${slide}/`) && Number(url.searchParams.get('width')) < 500);
  const ratio = await page.evaluate(() => devicePixelRatio);
  const width = Number(canvasOf(256).at(-1)!.searchParams.get('width'));
  expect(width % 64).toBe(0);
  expect(width).toBeGreaterThanOrEqual(Math.floor(box.width * ratio));
  expect(width).toBeLessThan(box.width * ratio + 64);

  const before = canvasOf(256).length;
  await page.getByRole('button', { name: 'Zoom in' }).click();
  await expect(page.getByTestId('zoom')).toHaveText('150%');
  await expect.poll(() => canvasOf(256).length).toBe(before + 1);
  await page.getByRole('button', { name: 'Fit the slide' }).click();
  await expect(page.getByTestId('zoom')).toHaveText('100%');

  // The agent changes the first slide while the second one is shown: only the first is drawn anew.
  await app.thumbnail(2).click();
  await app.mapOf(257);
  const thumbs = [256, 257, 258, 259, 260].map((slide) => thumbsOf(slide).length);
  expect(thumbs).toEqual([1, 1, 1, 1, 1]);
  await app.say('Make this shorter');
  await expect(app.log.getByText('I made the text shorter.')).toBeVisible();
  await expect(app.status).toContainText('Done');
  await expect(app.thumbnail(1)).toContainText('Q3 in one line');
  await expect.poll(() => thumbsOf(256).length).toBe(2);
  expect([257, 258, 259, 260].map((slide) => thumbsOf(slide).length)).toEqual([1, 1, 1, 1]);
});

test('the keyboard goes through the slides and selects elements', async ({ app, page }) => {
  await app.open('Keyboard');
  await app.thumbnail(1).focus();
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('ArrowDown');
  await expect(app.thumbnail(3)).toBeFocused();
  await expect(app.thumbnail(3)).toHaveAttribute('aria-current', 'true');
  await expect(app.thumbnail(1)).not.toHaveAttribute('aria-current', 'true');
  await page.keyboard.press('End');
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide 5/);
  await page.keyboard.press('Home');
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide 1/);
  await app.mapOf(256);

  await page.locator('summary', { hasText: 'Elements' }).focus();
  await page.keyboard.press('Enter');
  const element = page.getByRole('list', { name: 'Elements of the slide' }).getByRole('button').first();
  await element.focus();
  await page.keyboard.press('Space');
  await expect(element).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByTestId('selected')).toHaveCount(1);
  await page.keyboard.press('Escape');
  await expect(page.getByTestId('selected')).toHaveCount(0);
  await page.keyboard.press('PageDown');
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide 2/);
});

test('the page goes along with the agent, unless the person went elsewhere', async ({ app }) => {
  await app.open('Follow', 'empty');
  await app.say('Make me a deck');
  await app.card.getByRole('button', { name: /^Build/ }).click();
  await expect(app.log.getByText('The deck is built.')).toBeVisible();
  const followed = await app.canvas.getByRole('img').getAttribute('alt');
  expect(followed).not.toMatch(/^Slide 1/);

  await app.thumbnail(1).click();
  await app.say('Delete the last slide');
  await app.thumbnail(2).click();
  await app.card.getByRole('button', { name: 'Approve' }).click();
  await expect(app.thumbnails).toHaveCount(4);
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide 2/);
});
