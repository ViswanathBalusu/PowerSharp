import { expect, test } from '../fixtures/app.ts';
import { edit } from '../../support/deck.ts';

test('changes are listed, compared and taken back to a point', async ({ app, page }) => {
  await app.open('Way back');
  await app.say('Make this shorter');
  await expect(app.status).toContainText('Done');
  await app.thumbnail(5).click();
  await page.getByRole('button', { name: 'Delete the slide' }).click();
  await expect(app.thumbnails).toHaveCount(4);
  await app.thumbnail(1).click();
  await page.getByRole('button', { name: 'Hide the slide' }).click();
  await expect(app.thumbnail(1)).toContainText('Hidden');

  await page.getByRole('tab', { name: 'Versions' }).click();
  const changes = page.getByTestId('changes').getByRole('listitem');
  await expect(changes).toHaveCount(3);
  await expect(changes.nth(0)).toContainText('Hid or showed slides');
  await expect(changes.nth(0)).toContainText('You');
  await expect(changes.nth(1)).toContainText('Deleted slides');
  await expect(changes.nth(2)).toContainText('Changed text');
  await expect(changes.nth(2)).toContainText('The agent');

  await changes.nth(2).getByRole('button', { name: 'Compare' }).click();
  const dialog = page.getByRole('dialog', { name: 'Changed text' });
  await expect(dialog.getByText('1 element is different.')).toBeVisible();
  await expect(dialog.getByRole('img', { name: 'Slide 1: Q3 in one line, before' })).toBeVisible();
  await expect(dialog.getByRole('img', { name: 'Slide 1: Q3 in one line, after' })).toBeVisible();
  await dialog.getByRole('combobox', { name: 'Slide' }).selectOption({ label: 'Slide 2: Where we stand' });
  await expect(dialog.getByText('This slide is the same.')).toBeVisible();
  await page.keyboard.press('Escape');

  // Back to before the slide was deleted: two steps.
  await changes.nth(1).getByRole('button', { name: 'Undo up to here' }).click();
  await expect(app.thumbnails).toHaveCount(5);
  await expect(app.thumbnail(1)).not.toContainText('Hidden');
  await expect(app.thumbnail(1)).toContainText('Q3 in one line');
  await expect(changes.nth(0)).toContainText('undone');
  await expect(changes.nth(1)).toContainText('undone');
  await expect(changes.nth(1).getByRole('button')).toHaveCount(0);
  await expect(changes.nth(2).getByRole('button', { name: 'Undo this' })).toBeVisible();
});

test('a version is marked, compared and restored after a question', async ({ app, page }) => {
  const id = await app.open('Snapshots');
  await page.getByRole('tab', { name: 'Versions' }).click();
  await expect(page.getByText('Nothing has changed yet.')).toBeVisible();
  await page.getByLabel('Mark this version').fill('Before <the> board');
  await page.keyboard.press('Enter');
  const snapshots = page.getByTestId('snapshots').getByRole('listitem');
  await expect(snapshots).toHaveCount(1);
  await expect(snapshots.first()).toContainText('Before <the> board');
  await expect(snapshots.first()).toContainText('5 slides');

  await edit(app.server, id, { op: 'deleteSlide', slides: ['slide:257', 'slide:258'] }, { op: 'setText', target: 'slide:256/shape:2', text: 'Something else' });
  await expect(app.thumbnails).toHaveCount(3);
  await snapshots.first().getByRole('button', { name: 'Compare' }).click();
  const comparison = page.getByRole('dialog', { name: 'Before <the> board' });
  await expect(comparison.getByTestId('comparison').getByRole('img')).toHaveCount(2);
  await page.keyboard.press('Escape');

  const restore = snapshots.first().getByRole('button', { name: 'Restore' });
  await restore.click();
  const question = page.getByRole('dialog', { name: 'Go back to “Before <the> board”?' });
  await question.getByRole('button', { name: 'Leave the deck as it is' }).click();
  await expect(question).toBeHidden();
  await expect(app.thumbnails).toHaveCount(3);
  await restore.click();
  await question.getByRole('button', { name: 'Restore it' }).click();
  await expect(app.thumbnails).toHaveCount(5);
  await expect(app.thumbnail(1)).toContainText('Q3 review');
  await expect(app.thumbnail(2)).toContainText('Where we stand');
  await expect(page.getByTestId('changes').getByRole('listitem').first()).toContainText('Restored snapshot 1');

  // It is one change, and it can be undone.
  await page.getByRole('button', { name: 'Undo', exact: true }).click();
  await expect(app.thumbnails).toHaveCount(3);
  await expect(app.thumbnail(1)).toContainText('Something else');
});

test('a version that left the history is said to be out of reach', async ({ app, page }) => {
  const id = await app.open('Out of reach');
  await edit(app.server, id, { op: 'setText', target: 'slide:256/shape:2', text: 'Once' });
  await page.getByRole('tab', { name: 'Versions' }).click();
  await page.route('**/diff?**', (route) =>
    route.fulfill({ status: 400, contentType: 'application/problem+json', json: { title: 'x', status: 400, detail: 'The deck cannot go back to this version any more.', code: 'PSA4110' } }),
  );
  await page.getByTestId('changes').getByRole('button', { name: 'Compare' }).click();
  await expect(page.getByRole('dialog').getByRole('alert')).toContainText('The deck cannot go back to this version any more.');
});
