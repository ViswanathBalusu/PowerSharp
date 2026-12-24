import { startAgentServer } from '../../support/agentServer.ts';
import { startIdentityProvider } from '../../support/identityProvider.ts';
import { expect, test } from '../fixtures/app.ts';
import { watch } from '../fixtures/cspGuard.ts';

// The server checks real tokens here, and its content security policy names the provider. Only one answer is made up: how a server tells the app the authority and the client ID
// before the sign-in is an open decision, so the request without a token gets them from this test.
test('a person signs in at a provider with the code flow, and no token is kept anywhere', async ({ browser }, info) => {
  const port = 5340 + info.parallelIndex * 2;
  const app = `http://127.0.0.1:${port}`;
  // Tokens that end at once make the app get new ones all the time.
  const provider = await startIdentityProvider({ port: port + 1, app, clientId: 'web', audience: 'powersharp', scope: 'decks', lifetime: 5 });
  const server = await startAgentServer({
    port,
    settings: {
      PublicAddress: app,
      Authentication__Mode: 'bearer',
      Authentication__Issuer: provider.origin,
      Authentication__Audience: 'powersharp',
      Authentication__KeysAddress: `${provider.origin}/keys`,
      Authentication__ClientId: 'web',
      Authentication__WriteScope: 'decks',
    },
  });
  const context = await browser.newContext();
  try {
    const check = await watch(context, [app, provider.origin]);
    const page = await context.newPage();
    await page.route('**/api/v1/config', (route) =>
      'authorization' in route.request().headers()
        ? route.continue()
        : route.fulfill({ json: { authentication: { mode: 'bearer', authority: provider.origin, clientId: 'web', scopes: ['decks'] } } }),
    );
    await page.goto(`${app}/#/`);
    await expect(page.getByRole('heading', { name: 'Decks', exact: true })).toBeVisible();
    expect(page.url()).toBe(`${app}/#/`);
    await page.getByRole('button', { name: 'New deck' }).click();
    await page.getByRole('dialog').getByLabel('Name').fill('Signed in');
    await page.getByRole('dialog').getByRole('button', { name: 'Create' }).click();
    await expect(page.getByRole('heading', { name: 'Signed in' })).toBeVisible();
    const deck = page.url();

    const kept = await page.evaluate(() => ({ local: localStorage.length, session: sessionStorage.length, cookies: document.cookie }));
    expect(kept).toEqual({ local: 0, session: 0, cookies: '' });
    expect(provider.requests.slice(0, 2)).toEqual(['authorize', 'authorization_code']);
    expect(provider.requests).toContain('refresh_token');
    expect(provider.requests.filter((request) => request.startsWith('a wrong'))).toEqual([]);

    // After a reload the provider signs the person in again, and the same deck is there.
    await page.reload();
    await expect(page.getByRole('heading', { name: 'Signed in' })).toBeVisible();
    expect(page.url()).toBe(deck);

    // An answer that this page did not ask for is refused.
    await page.goto(`${app}/?code=forged&state=forged`);
    await expect(page.getByRole('alert').filter({ hasText: 'SIGN-IN' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();
    check();
  } finally {
    await context.close();
    await server.stop();
    await provider.close();
  }
});
