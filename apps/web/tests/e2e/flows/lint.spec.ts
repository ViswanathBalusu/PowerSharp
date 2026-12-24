import { expect, test } from '../fixtures/app.ts';
import { call, edit } from '../../support/deck.ts';

interface Finding {
  ruleId: string;
  severity: string;
  ref: string;
  title: string;
  suggestedOps: unknown[];
}

test('findings are listed, selected, fixed and given to the agent', async ({ app, page }) => {
  const id = await app.open('Findings');
  const lintOf = async (query = ''): Promise<{ total: number; findings: Finding[] }> =>
    (await (await call(app.server, `/api/v1/workspaces/${id}/lint?limit=200${query}`)).json()) as { total: number; findings: Finding[] };
  await edit(app.server, id, {
    op: 'addShape',
    parent: 'slide:257',
    kind: 'autoShape',
    preset: 'rect',
    name: 'Far out',
    bounds: { x: '30cm', y: '12cm', width: '8cm', height: '3cm' },
    text: 'Out',
  });
  const all = await lintOf();
  const fixable = all.findings.find((finding) => finding.suggestedOps.length > 0 && finding.ref.startsWith('slide:257/'));
  expect(fixable, JSON.stringify(all.findings.map(({ ruleId, ref, suggestedOps }) => [ruleId, ref, suggestedOps.length]))).toBeDefined();

  await page.getByRole('tab', { name: 'Check' }).click();
  const panel = page.getByRole('tabpanel', { name: 'Check' });
  await expect(panel.getByRole('status').first()).toContainText(`${all.total} finding`);
  await expect(panel.getByTestId('findings').getByRole('listitem')).toHaveCount(all.total);
  await expect(panel.getByRole('heading', { level: 4, name: 'Slide 2: Where we stand' }).first()).toBeVisible();

  const item = panel.getByRole('listitem').filter({ hasText: fixable!.ruleId }).first();
  await item.getByRole('button', { name: 'Select' }).click();
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide/);
  await expect(page.getByTestId('selected')).toHaveCount(1);

  // The fix is one change of the person for the version that was checked.
  const batches = app.batches();
  await item.getByRole('button', { name: 'Fix it' }).click();
  await expect.poll(async () => (await lintOf()).findings.some((finding) => finding.ruleId === fixable!.ruleId && finding.ref === fixable!.ref)).toBe(false);
  expect(batches).toHaveLength(1);
  await expect(page.getByRole('button', { name: 'Undo', exact: true })).toBeEnabled();

  const [severity] = (await lintOf()).findings.map((finding) => finding.severity);
  if (severity !== undefined) {
    const some = await lintOf(`&severity=${severity}`);
    await panel.getByRole('combobox', { name: 'Show' }).selectOption(severity);
    await expect(panel.getByTestId('findings').getByRole('listitem')).toHaveCount(some.total);
    await app.composer.evaluate((field: HTMLTextAreaElement) => {
      field.value = 'Half a thought';
      field.dispatchEvent(new Event('input', { bubbles: true }));
    });
    await panel.getByRole('button', { name: 'Ask the agent' }).first().click();
    await expect(page.getByRole('tab', { name: 'Conversation' })).toHaveAttribute('aria-selected', 'true');
    await expect(app.log.getByText(/^Fix the finding/)).toBeVisible();
    await expect(app.log.getByText('I looked at the finding.')).toBeVisible();
    await expect(app.composer).toHaveValue('Half a thought');
  }
});

test('a fix for a deck that has changed is refused and shown', async ({ app, page }) => {
  const id = await app.open('Too late');
  await edit(app.server, id, { op: 'addShape', parent: 'slide:257', kind: 'autoShape', preset: 'rect', bounds: { x: '30cm', y: '12cm', width: '8cm', height: '3cm' } });
  await page.getByRole('tab', { name: 'Check' }).click();
  const fix = page.getByRole('button', { name: 'Fix it' }).first();
  await expect(fix).toBeVisible();
  let isLate = false;
  await page.route('**/operations', async (route) => {
    // Taking the route away would let the request go.
    if (isLate) return route.continue();
    isLate = true;
    await edit(app.server, id, { op: 'setSlideHidden', slides: ['slide:260'], hidden: true });
    await route.continue();
  });
  await fix.click();
  await expect(app.conflict).toContainText('The finding was not fixed');
  await expect(app.thumbnail(5)).toContainText('Hidden');
  await app.conflict.getByRole('button', { name: /^Dismiss/ }).click();
  await expect(app.conflict).toHaveCount(0);
});
