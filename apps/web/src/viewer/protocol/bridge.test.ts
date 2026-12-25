import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ORIGIN, picture, ScriptedHost, settle } from '../testing/scriptedHost';
import { Bridge, type HostEvents } from './bridge';

const quiet = () => ({ context: vi.fn<HostEvents['context']>(), input: vi.fn(), result: vi.fn<HostEvents['result']>(), cancelled: vi.fn(), teardown: vi.fn() });

let host: ScriptedHost;
let events: ReturnType<typeof quiet>;
let bridge: Bridge;

beforeEach(() => {
  host = new ScriptedHost({ theme: 'dark' });
  events = quiet();
  bridge = new Bridge(host.port, events, '1.2.3');
});

const open = async () => {
  await bridge.start();
  host.notify('ui/notifications/tool-input', { arguments: { deck: 'd' } });
  host.notify('ui/notifications/tool-result', { content: [], structuredContent: { version: 1 } });
};

describe('the start', () => {
  it('has the messages in the order of the protocol', async () => {
    await bridge.start();
    expect(host.sent).toEqual([
      {
        jsonrpc: '2.0',
        id: 1,
        method: 'ui/initialize',
        params: { protocolVersion: '2026-01-26', appInfo: { name: 'powersharp-deck-viewer', version: '1.2.3' }, appCapabilities: { availableDisplayModes: ['inline', 'fullscreen'] } },
      },
      { jsonrpc: '2.0', method: 'ui/notifications/initialized' },
    ]);
    expect(events.context).toHaveBeenCalledExactlyOnceWith({ theme: 'dark' });
  });

  it('sends nothing else before the tool has a result', async () => {
    bridge.sizeChanged(300, 200);
    await bridge.start();
    bridge.sizeChanged(400, 300);
    await expect(bridge.callTool('render_slide', {})).rejects.toThrow();
    await expect(bridge.readResource('powersharp://decks/d/view')).rejects.toThrow();
    await expect(bridge.updateModelContext({ content: [], structuredContent: {} })).rejects.toThrow();
    await expect(bridge.requestDisplayMode('fullscreen')).rejects.toThrow();
    host.notify('ui/notifications/tool-input', { arguments: { slide: 'slide:1' } });
    expect(events.input).toHaveBeenCalledExactlyOnceWith({ slide: 'slide:1' });
    expect(host.methods).toEqual(['ui/initialize', 'ui/notifications/initialized']);
    // Then it tells the size that it has by now.
    host.notify('ui/notifications/tool-result', { content: [] });
    expect(host.sent.slice(2)).toEqual([{ jsonrpc: '2.0', method: 'ui/notifications/size-changed', params: { width: 400, height: 300 } }]);
  });

  it('says to nobody but the host what comes after the first message', async () => {
    await open();
    bridge.sizeChanged(1, 1);
    expect(host.origins).toEqual(['*', ORIGIN, ORIGIN]);
  });

  it('fails when the host refuses', async () => {
    const port = { ...host.port, post: (message: Record<string, unknown>) => host.say({ jsonrpc: '2.0', id: message['id'], error: { code: -32602, message: 'No' } }) };
    await expect(new Bridge(port, events, '1').start()).rejects.toThrow('No');
  });
});

describe('an open viewer', () => {
  beforeEach(open);

  it('gives the result in its form, whatever the host sends', () => {
    expect(events.result).toHaveBeenLastCalledWith({ content: [], structuredContent: { version: 1 }, isError: false });
    host.notify('ui/notifications/tool-result', { content: ['x', { type: 'text' }], structuredContent: [1], isError: 'yes' });
    expect(events.result).toHaveBeenLastCalledWith({ content: [{ type: 'text' }], structuredContent: null, isError: false });
  });

  it('calls a tool, reads a resource and asks for a display mode', async () => {
    host.answer = (method) => ({ 'tools/call': picture('slide:256'), 'resources/read': { contents: [{ text: 'outline' }] }, 'ui/request-display-mode': { mode: 'fullscreen' } })[method];
    expect((await bridge.callTool('render_slide', { slide: 'slide:256' })).structuredContent).toMatchObject({ slide: 'slide:256' });
    expect(await bridge.readResource('powersharp://decks/d/view')).toBe('outline');
    expect(await bridge.requestDisplayMode('fullscreen')).toBe('fullscreen');
    expect(host.sent.slice(-3).map((message) => message['params'])).toEqual([{ name: 'render_slide', arguments: { slide: 'slide:256' } }, { uri: 'powersharp://decks/d/view' }, { mode: 'fullscreen' }]);
  });

  it('gives the error of the host to who asked', async () => {
    host.answer = () => {
      throw new Error('not now');
    };
    await expect(bridge.callTool('render_slide', {})).rejects.toThrow('not now');
  });

  it('tells a size once, in whole pixels', () => {
    const before = host.sent.length;
    bridge.sizeChanged(300.2, 200.7);
    bridge.sizeChanged(300.4, 200.9);
    bridge.sizeChanged(300.4, 400);
    expect(host.sent.slice(before).map((message) => message['params'])).toEqual([
      { width: 301, height: 201 },
      { width: 301, height: 400 },
    ]);
  });

  it('takes a change of the context and a cancellation', () => {
    host.notify('ui/notifications/host-context-changed', { theme: 'light' });
    host.notify('ui/notifications/tool-cancelled', { reason: 'enough' });
    expect(events.context).toHaveBeenLastCalledWith({ theme: 'light' });
    expect(events.cancelled).toHaveBeenCalledOnce();
  });

  it('leaves a notification that it does not know, and refuses such a request', () => {
    const before = host.sent.length;
    host.notify('ui/notifications/tomorrow', {});
    host.notify('ui/notifications/tool-input-partial', { arguments: {} });
    expect(host.sent).toHaveLength(before);
    host.say({ jsonrpc: '2.0', id: 'a', method: 'ui/dance' });
    host.say({ jsonrpc: '2.0', id: 'b', method: 'ping' });
    expect(host.sent.slice(before)).toEqual([
      { jsonrpc: '2.0', id: 'a', error: { code: -32601, message: 'Method not found' } },
      { jsonrpc: '2.0', id: 'b', result: {} },
    ]);
  });

  it('does not hear another origin, another window or what is no message', () => {
    const calls = events.result.mock.calls.length;
    const message = { jsonrpc: '2.0', method: 'ui/notifications/tool-result', params: {} };
    host.say(message, 'https://other.example');
    host.say(message, ORIGIN, false);
    host.say({ ...message, jsonrpc: '1.0' });
    host.say('text');
    host.say(null);
    host.say([message]);
    expect(events.result).toHaveBeenCalledTimes(calls);
  });

  it('does not take an answer from another origin', async () => {
    host.answer = () => new Promise(() => undefined);
    const answer = bridge.requestDisplayMode('fullscreen');
    const { id } = host.sent.at(-1)!;
    host.say({ jsonrpc: '2.0', id, result: { mode: 'wrong' } }, 'https://other.example');
    host.say({ jsonrpc: '2.0', id, result: { mode: 'inline' } });
    expect(await answer).toBe('inline');
  });

  it('lets go of everything before it answers that it is taken away', async () => {
    host.answer = () => new Promise(() => undefined);
    const lost = expect(bridge.callTool('render_slide', {})).rejects.toThrow();
    const order: string[] = [];
    events.teardown.mockImplementation(() => order.push(`dispose after ${host.sent.length}`));
    const before = host.sent.length;
    host.say({ jsonrpc: '2.0', id: 9, method: 'ui/resource-teardown', params: { reason: 'closed' } });
    expect(order).toEqual([`dispose after ${before}`]);
    expect(host.sent.at(-1)).toEqual({ jsonrpc: '2.0', id: 9, result: {} });
    expect(host.isListening).toBe(false);
    await lost;
    bridge.sizeChanged(9, 9);
    await expect(bridge.callTool('render_slide', {})).rejects.toThrow();
    expect(host.sent).toHaveLength(before + 1);
  });

  it('does not wait for ever', async () => {
    vi.useFakeTimers();
    try {
      host.answer = () => new Promise(() => undefined);
      const lost = expect(bridge.readResource('x')).rejects.toThrow();
      await vi.advanceTimersByTimeAsync(120_000);
      await lost;
    } finally {
      vi.useRealTimers();
    }
  });
});

it('has nothing to say to a page without a host', async () => {
  await settle();
  expect(host.sent).toEqual([]);
});
