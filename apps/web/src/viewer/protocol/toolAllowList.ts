/**
 * The tools that the viewer may call (FR-AGT-333). All of them only read. The viewer looks at a deck, so a tool that changes, saves or exports one is never on this list; bridge.ts refuses every
 * other name before a message leaves the viewer.
 */
export const READ_ONLY_TOOLS = ['render_slide', 'lint_presentation', 'list_open_presentations'] as const;

export type ReadOnlyTool = (typeof READ_ONLY_TOOLS)[number];

export const isAllowed = (name: string): name is ReadOnlyTool => (READ_ONLY_TOOLS as readonly string[]).includes(name);
