import { test as base, type Locator, type Page } from '@playwright/test';
import { startAgentServer, type RunningServer } from '../../support/agentServer.ts';
import { createWorkspace, makeDeck } from '../../support/deck.ts';
import { startLine, type Line } from '../../support/proxy.ts';
import { watch } from './cspGuard.ts';

export { expect } from '@playwright/test';

/** The app as a person sees it. */
export class App {
  constructor(
    readonly page: Page,
    readonly server: RunningServer,
    readonly sample: Uint8Array<ArrayBuffer>,
    private readonly origin = server.origin,
  ) {}

  /** Opens the address that the server printed. */
  async signIn(): Promise<void> {
    await this.page.goto(`${this.origin}/#token=${this.server.token}`);
    // By its place and not by its words, for the runs in another language.
    await this.page.locator('main h1').waitFor();
  }

  /** Opens a new deck: an empty one, or one with five slides. */
  async open(title: string, slides: 'empty' | 'sample' | Uint8Array<ArrayBuffer> = 'sample'): Promise<string> {
    const id = await createWorkspace(this.server, title, slides === 'sample' ? this.sample : slides === 'empty' ? undefined : slides);
    await this.signIn();
    await this.page.goto(`${this.origin}/#/w/${id}`);
    await this.page.getByRole('heading', { name: title }).waitFor();
    if (slides !== 'empty') await this.mapOf(256);
    return id;
  }

  /** Waits until the elements of a slide can be selected. */
  async mapOf(slide: number): Promise<void> {
    await this.page.locator(`[data-testid="canvas"][data-map^="slide:${slide} "]`).waitFor();
  }

  get composer(): Locator {
    return this.page.getByLabel('Message to the agent');
  }

  async say(text: string): Promise<void> {
    await this.composer.fill(text);
    await this.composer.press('Enter');
  }

  /** The conversation. The live region has the same words, so a text is looked for here and not on the whole page. */
  get log(): Locator {
    return this.page.getByRole('region', { name: 'Messages' });
  }

  get canvas(): Locator {
    return this.page.getByTestId('canvas');
  }

  get card(): Locator {
    return this.page.getByTestId('interaction');
  }

  thumbnail(number: number): Locator {
    return this.page.getByRole('navigation', { name: 'Slides' }).getByRole('listitem').nth(number - 1).getByRole('button');
  }

  get thumbnails(): Locator {
    return this.page.getByRole('navigation', { name: 'Slides' }).getByRole('listitem');
  }

  /** The last refusal of a change that was made for an older deck. */
  get conflict(): Locator {
    return this.page.getByTestId('conflict');
  }

  /** Selects an element on the slide by the list of elements, and waits for its handles. */
  async select(name: string): Promise<void> {
    const list = this.page.getByRole('list', { name: 'Elements of the slide' });
    if (!(await list.isVisible())) await this.page.getByText(/^Elements/).click();
    await list.getByRole('button', { name, exact: true }).click();
    await this.page.getByTestId('handles').waitFor();
  }

  /** The batches of operations that the page sends from now on. */
  batches(): { ifMatchVersion: number; ops: { op: string; [member: string]: unknown }[] }[] {
    const batches: ReturnType<App['batches']> = [];
    this.page.on('request', (request) => {
      if (request.url().endsWith('/operations')) batches.push(request.postDataJSON() as (typeof batches)[number]);
    });
    return batches;
  }

  get status(): Locator {
    return this.page.getByTestId('run-status');
  }
}

interface Workers {
  server: RunningServer;
  sample: Uint8Array<ArrayBuffer>;
}

interface Tests {
  app: App;
  line: Line;
  guard: void;
}

export const test = base.extend<Tests, Workers>({
  server: [
    // eslint-disable-next-line no-empty-pattern -- Playwright reads the names of the fixtures from this pattern.
    async ({}, use, info) => {
      const server = await startAgentServer({ port: 5320 + info.parallelIndex });
      await use(server);
      await server.stop();
    },
    { scope: 'worker', timeout: 90_000 },
  ],
  sample: [async ({ server }, use) => use(await makeDeck(server)), { scope: 'worker', timeout: 60_000 }],
  line: async ({ server }, use) => {
    const line = await startLine(server.origin);
    await use(line);
    await line.close();
  },
  guard: [
    async ({ context, server, line }, use) => {
      const check = await watch(context, [server.origin, line.origin]);
      await use();
      check();
    },
    { auto: true },
  ],
  app: async ({ page, server, sample }, use) => use(new App(page, server, sample)),
});

/** The name of the browser's key for the next control: Safari goes to buttons and links only with the Option key. */
export const tabKey = (browserName: string): string => (browserName === 'webkit' && process.platform === 'darwin' ? 'Alt+Tab' : 'Tab');
