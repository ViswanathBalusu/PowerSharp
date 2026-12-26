// A command can go on in another deck: a translation runs in the copy that was made for it. The request waits here until the page of that deck is open. It is kept in memory only and is
// in no address.
const waiting = new Map<string, string>();

export const handOver = (workspace: string, request: string): void => void waiting.set(workspace, request);

/** Gives the request that waits for a deck, once. */
export function takeOver(workspace: string): string | null {
  const request = waiting.get(workspace) ?? null;
  waiting.delete(workspace);
  return request;
}
