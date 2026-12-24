import { expect, test } from '../fixtures/app.ts';

test('a long answer streams in, is announced in a few updates and can be stopped', async ({ app, page }) => {
  await app.open('Stop');
  await page.evaluate(() => {
    const region = document.querySelector('[data-testid="live-region"]')!;
    const said: string[] = [];
    (window as unknown as { said: string[] }).said = said;
    new MutationObserver(() => said.push(region.textContent ?? '')).observe(region, { childList: true, characterData: true, subtree: true });
  });
  await app.say('Give me a long answer');
  await expect(app.log.getByText('Sentence 5 of a long answer.')).toBeVisible();
  await expect(app.status).toContainText('The agent is working');
  await page.waitForTimeout(6_000);
  const said = await page.evaluate(() => (window as unknown as { said: string[] }).said);
  expect(said.length).toBeGreaterThanOrEqual(2);
  expect(said.length).toBeLessThanOrEqual(5);

  await app.status.getByRole('button', { name: 'Stop' }).click();
  await expect(app.status).toContainText('Stopped');
  await expect(app.status.getByRole('button', { name: 'Stop' })).toHaveCount(0);
  await expect(app.log.getByText('Sentence 120 of a long answer.')).toHaveCount(0);
  // The next message is taken.
  await app.say('Hello');
  await expect(app.log.getByText('I have nothing to change.')).toBeVisible();
});

test('a message that is sent while the agent works goes out when it is done', async ({ app, page }) => {
  await app.open('Queue');
  await app.say('Give me a long answer');
  await expect(app.log.getByText('Sentence 2 of a long answer.')).toBeVisible();
  await app.say('Hello');
  await expect(page.getByText('Goes out when the agent is done')).toBeVisible();
  await expect(app.composer).toHaveValue('Hello');
  await app.status.getByRole('button', { name: 'Stop' }).click();
  await expect(app.log.getByText('I have nothing to change.')).toBeVisible();
  await expect(app.composer).toHaveValue('');
  await expect(page.getByText('Goes out when the agent is done')).toHaveCount(0);
});

test('a failed run is shown with its code and its hint', async ({ app, page }) => {
  await app.open('Failure');
  await app.say('Please fail');
  await expect(page.getByRole('alert').filter({ hasText: 'PSA4109' })).toBeVisible();
  await expect(app.status).toContainText('Failed');
  await app.say('Hello');
  await expect(app.log.getByText('I have nothing to change.')).toBeVisible();
  await expect(app.log.getByText('PSA4109')).toHaveCount(0);
});

test('a refused message comes back into the field', async ({ app, page }) => {
  await app.open('Refused');
  await page.route('**/agui', (route) => route.fulfill({ status: 409, contentType: 'application/problem+json', json: { title: 'x', status: 409, detail: 'Another run is going on.', code: 'PSA4102' } }));
  await app.say('Hello there');
  await expect(page.getByRole('alert').filter({ hasText: 'PSA4102' })).toBeVisible();
  await expect(app.composer).toHaveValue('Hello there');
});

test('the message carries what the person points at, unless it is taken out', async ({ app, page }) => {
  await app.open('Chips');
  const clients: unknown[] = [];
  page.on('request', (request) => {
    if (request.url().endsWith('/agui')) clients.push((request.postDataJSON() as { state: { client: unknown } }).state.client);
  });
  const chips = page.getByRole('list', { name: 'Goes with your message' });
  await page.getByText(/^Elements/).click();
  await page.getByRole('list', { name: 'Elements of the slide' }).getByRole('button').first().click();
  await expect(chips).toContainText('1 selected element');
  await app.say('Hello');
  await expect(app.status).toContainText('Done');
  await chips.getByRole('button', { name: 'Do not mention the selection' }).click();
  await chips.getByRole('button', { name: 'Do not mention slide 1' }).click();
  await expect(chips).toHaveCount(0);
  await app.say('Hello again');
  await expect.poll(() => clients.length).toBe(2);
  expect(clients).toEqual([
    { currentSlide: 'slide:256', selection: [expect.stringMatching(/^slide:256\/shape:\d+$/)], view: { zoom: 1 } },
    { currentSlide: null, selection: [], view: { zoom: 1 } },
  ]);
});

test('text of the model is never HTML, and a ref leads to its element', async ({ app, page }) => {
  await app.open('Markdown');
  await app.say('What would you change?');
  const log = page.getByRole('region', { name: 'Messages' });
  await expect(log.getByRole('heading', { name: 'What I would change' })).toBeVisible();
  await expect(log).toContainText('<img src=x onerror="alert(1)"><script>alert(2)</script>');
  await expect(log.locator('img, script')).toHaveCount(0);
  await expect(log.getByRole('link')).toHaveCount(1);
  const link = log.getByRole('link', { name: 'the guide' });
  await expect(link).toHaveAttribute('href', 'https://example.com/guide');
  await expect(link).toHaveAttribute('rel', 'noopener noreferrer');
  await expect(link).toHaveAttribute('target', '_blank');
  await log.getByRole('button', { name: 'slide 2, element' }).click();
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide 2/);
  await expect(page.getByTestId('selected')).toHaveAttribute('data-ref', 'slide:257/shape:2');
});

test('steps say what was done, and show the request to who wants it', async ({ app, page }) => {
  await app.open('Steps');
  await app.thumbnail(2).click();
  await app.say('Make this shorter');
  const step = page.locator('details', { hasText: 'Changed 1 element on slide' });
  await expect(step).toBeVisible();
  await expect(step.getByText('apply_operations')).toBeHidden();
  await step.locator('summary').click();
  await expect(step.getByText('"setText"').first()).toBeVisible();
});

test('the conversation is there after a reload, and a new one begins without it', async ({ app, page }) => {
  await app.open('Reload');
  await app.say('Hello');
  await expect(app.log.getByText('I have nothing to change.')).toBeVisible();
  await expect(app.status).toContainText('Done');
  await page.reload();
  await expect(app.log.getByText('I have nothing to change.')).toBeVisible();
  await page.getByRole('button', { name: 'Start anew' }).click();
  await expect(app.log.getByText('I have nothing to change.')).toHaveCount(0);
  await app.say('Hello once more');
  await expect(app.log.getByText('I have nothing to change.')).toHaveCount(1);
});

test('a second page shows a run of the first one, and the answer when it is done', async ({ app, page, context }) => {
  const id = await app.open('Two pages');
  await app.say('Hello');
  await expect(app.status).toContainText('Done');
  const other = await context.newPage();
  await other.goto(`${app.server.origin}/#token=${app.server.token}`);
  await other.getByRole('heading', { name: 'Decks', exact: true }).waitFor();
  await other.goto(`${app.server.origin}/#/w/${id}`);
  await expect(other.getByText('I have nothing to change.')).toBeVisible();
  await app.say('Give me a long answer');
  await expect(other.getByTestId('run-status')).toContainText('The agent is working');
  await other.getByTestId('run-status').getByRole('button', { name: 'Stop' }).click();
  await expect(other.getByTestId('run-status')).toContainText('Stopped');
  await expect(other.getByText('Give me a long answer')).toBeVisible();
  await expect(app.status).toContainText('Stopped');
  await expect(page.getByRole('alert').filter({ hasText: /\S/ })).toHaveCount(0);
});
