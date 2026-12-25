import { describe, expect, it } from 'vitest';
import { ScriptedHost } from '../testing/scriptedHost';
import { Bridge } from './bridge';
import { isAllowed, READ_ONLY_TOOLS, type ReadOnlyTool } from './toolAllowList';

const CHANGING = ['apply_operations', 'build_from_outline', 'create_presentation', 'open_presentation', 'save_presentation', 'export_presentation', 'undo', 'close_presentation', 'toString', '__proto__', 'Render_Slide', ''];

describe('the tools of the viewer', () => {
  it('only read', () => expect([...READ_ONLY_TOOLS]).toEqual(['render_slide', 'lint_presentation', 'list_open_presentations']));

  it.each(CHANGING)('do not have %j, and the bridge sends no message for it', async (name) => {
    expect(isAllowed(name)).toBe(false);
    const host = new ScriptedHost();
    const nothing = () => undefined;
    const bridge = new Bridge(host.port, { context: nothing, input: nothing, result: nothing, cancelled: nothing, teardown: nothing }, '1');
    await bridge.start();
    host.notify('ui/notifications/tool-result', { content: [] });
    const before = host.sent.length;
    await expect(bridge.callTool(name as ReadOnlyTool, {})).rejects.toThrow();
    expect(host.sent).toHaveLength(before);
  });
});
