import type { AgentTransport, Send } from './AgentTransport';

/** Gets the transport of the app. The client is loaded when a deck is opened, so the list of decks does not wait for it. */
export async function createTransport(send: Send): Promise<AgentTransport> {
  // The client checks events with Zod, which makes functions out of strings when it can. The content security policy forbids that, so it is told not to try. Zod reads this
  // setting when it is loaded (its documented option `jitless`).
  (globalThis as { __zod_globalConfig?: object }).__zod_globalConfig = { jitless: true };
  const { AgUiClientTransport } = await import('./AgUiClientTransport');
  return new AgUiClientTransport(send);
}
