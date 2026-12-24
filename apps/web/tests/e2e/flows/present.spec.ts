import { expect, test } from '../fixtures/app.ts';

test('the slides are shown on the whole screen, by pointer and by keyboard', async ({ app, page }) => {
  await app.open('Present');
  const open = page.getByRole('button', { name: 'Show full screen' });
  await open.click();
  const view = page.getByRole('dialog', { name: 'Slides, full screen' });
  const picture = view.getByRole('img');
  await expect(picture).toHaveAttribute('alt', 'Slide 1: Q3 review');
  await expect(view.getByRole('button', { name: 'Previous slide' })).toBeDisabled();
  const box = (await picture.boundingBox())!;
  const size = await page.evaluate(() => ({ width: innerWidth, height: innerHeight }));
  expect(Math.min(Math.abs(box.width - size.width), Math.abs(box.height - size.height))).toBeLessThan(2);

  await view.getByRole('button', { name: 'Next slide' }).click();
  await expect(picture).toHaveAttribute('alt', /^Slide 2/);
  await picture.click();
  await expect(picture).toHaveAttribute('alt', /^Slide 3/);
  await page.keyboard.press('ArrowRight');
  await expect(picture).toHaveAttribute('alt', /^Slide 4/);
  await page.keyboard.press('End');
  await expect(picture).toHaveAttribute('alt', /^Slide 5/);
  await page.keyboard.press('PageDown');
  await expect(view.getByText('5 of 5')).toBeVisible();
  await page.keyboard.press('ArrowLeft');
  await expect(picture).toHaveAttribute('alt', /^Slide 4/);
  // Only a picture: nothing that plays.
  await expect(view.locator('video, audio, iframe, object, embed')).toHaveCount(0);
  expect(await view.evaluate((element) => element.getAnimations({ subtree: true }).length)).toBe(0);

  await page.keyboard.press('Escape');
  await expect(view).toBeHidden();
  await expect(open).toBeFocused();
  // The page is on the slide that was shown last.
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide 4/);
  await expect.poll(() => page.evaluate(() => document.fullscreenElement === null)).toBe(true);
});
