import { describe, expect, it, vi } from 'vitest';
import { BlobImage } from './blobImage';
import { ApiClient, RequestQueue, type FetchFunction } from './client';

const TOKEN = 'secret-token-0123456789';
const json = (value: unknown, status = 200, type = 'application/json') =>
  new Response(status === 204 ? null : JSON.stringify(value), { status, headers: { 'Content-Type': type, 'Retry-After': '3' } });

function clientWith(answer: (path: string) => Response = () => json({ workspaces: [], templates: [], threads: [], artifact: {} })) {
  const fetch = vi.fn<FetchFunction>((path) => Promise.resolve(answer(path)));
  const rejected = vi.fn();
  return { fetch, rejected, client: new ApiClient({ get: () => Promise.resolve(TOKEN), rejected }, fetch) };
}

describe('ApiClient', () => {
  it('has the token in the header of every request and in no address, nor a title or a file name', async () => {
    const { client, fetch } = clientWith();
    const { signal } = new AbortController();
    const file = new File(['x'], "geheim (1) 'ä'.pptx");
    const size = { width: 640, height: 360 };
    await client.config();
    await client.templates();
    await client.workspaces();
    await client.createWorkspace({ title: 'geheim' });
    await client.createWorkspaceFrom(file);
    await client.renameWorkspace('w', 'geheim');
    await client.deleteWorkspace('w');
    await client.state('w');
    await client.events('w', 12, signal);
    await client.threads('w');
    await client.createThread('w');
    await client.thread('w', 't');
    await client.cancelRun('r');
    await client.interaction('w', 'i');
    await client.history('w', 'undo', 3);
    await client.upload('w', file);
    await client.exportDeck('w', 'pdf', 'geheim.pdf');
    await client.hitMap('w', 'slide:256', size, 'all', signal);
    await client.picture(client.slideImagePath('w', { ref: 'slide:256', rev: 4 }, 'ab-12', size), signal);
    await client.picture(client.previewPath('w', 'i', 2), signal);
    await client.deck('w');
    await client.artifact('w', 'a');
    expect(fetch.mock.calls).toHaveLength(22);
    for (const [path, init] of fetch.mock.calls) {
      expect(path).toMatch(/^\/api\/v1\//);
      expect(path).not.toContain(TOKEN);
      expect(path).not.toMatch(/geheim|token/);
      expect(new Headers(init?.headers).get('Authorization')).toBe('Bearer ' + TOKEN);
      expect(init).toMatchObject({ credentials: 'omit', redirect: 'error', referrerPolicy: 'no-referrer' });
    }
    expect(new Headers(fetch.mock.calls[8]![1]?.headers).get('Last-Event-ID')).toBe('12');
    expect(new Headers(fetch.mock.calls[4]![1]?.headers).get('Content-Disposition')).toBe("attachment; filename*=UTF-8''geheim%20%281%29%20%27%C3%A4%27.pptx");
    expect(fetch.mock.calls[18]![0]).toBe('/api/v1/workspaces/w/slides/256/image?width=640&height=360&rev=4&deck=ab');
  });

  it('keeps an ID in its place in the address', async () => {
    const { client, fetch } = clientWith();
    await client.state('../../x?y#z');
    expect(fetch.mock.calls[0]![0]).toBe('/api/v1/workspaces/..%2F..%2Fx%3Fy%23z/state');
  });

  it('reads a problem document', async () => {
    const { client } = clientWith(() =>
      json({ type: 'about:blank', title: 'Conflict', status: 409, detail: 'Nothing was changed.', code: 'PSA3801', hint: 'Read again.' }, 409, 'application/problem+json'),
    );
    await expect(client.workspaces()).rejects.toMatchObject({ message: 'Nothing was changed.', status: 409, code: 'PSA3801', hint: 'Read again.', retryAfter: 3 });
  });

  it('prefers the message of the first error, and copes with an answer that is no problem document', async () => {
    const { client } = clientWith(() => json({ title: 'x', detail: 'Nothing was changed.', code: 'PSA2701', errors: [{ message: 'Unknown format.' }] }, 422));
    await expect(client.workspaces()).rejects.toMatchObject({ message: 'Unknown format.', code: 'PSA2701' });
    const proxy = clientWith(() => new Response('<html>Bad gateway</html>', { status: 502 }));
    await expect(proxy.client.workspaces()).rejects.toMatchObject({ status: 502, code: 'HTTP 502' });
  });

  it('says when the server is not there', async () => {
    const client = new ApiClient({ get: () => Promise.resolve(null), rejected: () => {} }, () => Promise.reject(new TypeError('fetch failed')));
    await expect(client.workspaces()).rejects.toMatchObject({ code: 'NETWORK', status: 0 });
  });

  it('reports a token that the server refused', async () => {
    const { client, rejected } = clientWith(() => json({ title: 'Unauthorized', status: 401 }, 401));
    await expect(client.workspaces()).rejects.toMatchObject({ status: 401 });
    expect(rejected).toHaveBeenCalledWith(TOKEN);
  });
});

describe('RequestQueue', () => {
  it('runs at most as many as it may, and goes on after a failure', async () => {
    const queue = new RequestQueue(2);
    let running = 0;
    let most = 0;
    const work = async (i: number) => {
      most = Math.max(most, ++running);
      await new Promise((resolve) => setTimeout(resolve, 1));
      running--;
      if (i === 1) throw new Error('one fails');
      return i;
    };
    const results = await Promise.allSettled([0, 1, 2, 3, 4, 5].map((i) => queue.run(() => work(i))));
    expect(most).toBe(2);
    expect(results.filter((result) => result.status === 'fulfilled')).toHaveLength(5);
  });
});

describe('BlobImage', () => {
  function image() {
    const loads = new Map<string, { resolve: (blob: Blob) => void; reject: (error: unknown) => void; signal: AbortSignal }>();
    const live = new Set<string>();
    const shown: (string | null)[] = [];
    const failed = vi.fn();
    let next = 1;
    const load = vi.fn((path: string, signal: AbortSignal) => new Promise<Blob>((resolve, reject) => loads.set(path, { resolve, reject, signal })));
    const picture = new BlobImage(load, (url) => shown.push(url), failed, {
      create: () => {
        const url = 'blob:' + next++;
        live.add(url);
        return url;
      },
      revoke: (url) => void live.delete(url),
    });
    return { picture, load, loads, live, shown, failed };
  }
  const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

  it('shows a picture until the next one is there, and revokes it then', async () => {
    const { picture, load, loads, live, shown } = image();
    picture.show('/a');
    picture.show('/a');
    expect(load).toHaveBeenCalledTimes(1);
    loads.get('/a')!.resolve(new Blob());
    await settle();
    picture.show('/b');
    expect([...live]).toEqual(['blob:1']);
    loads.get('/b')!.resolve(new Blob());
    await settle();
    expect([...live]).toEqual(['blob:2']);
    expect(shown).toEqual(['blob:1', 'blob:2']);
    picture.dispose();
    expect(live.size).toBe(0);
  });

  it('drops an answer that comes too late, and tries again after a failure', async () => {
    const { picture, load, loads, live, failed } = image();
    picture.show('/a');
    picture.show('/b');
    expect(loads.get('/a')!.signal.aborted).toBe(true);
    loads.get('/a')!.resolve(new Blob());
    loads.get('/b')!.reject(new Error('down'));
    await settle();
    expect(live.size).toBe(0);
    expect(failed).toHaveBeenCalledTimes(1);
    picture.show('/b');
    expect(load).toHaveBeenCalledTimes(3);
  });
});
