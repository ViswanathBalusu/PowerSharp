// The messages of MCP Apps 2026-01-26 between a view and its host, as far as the viewer uses them (FR-AGT-331). Everything that comes from the host is `unknown` until a function here or in
// ../data.ts has looked at it.

export const PROTOCOL_VERSION = '2026-01-26';

export const METHODS = {
  initialize: 'ui/initialize',
  initialized: 'ui/notifications/initialized',
  toolInput: 'ui/notifications/tool-input',
  toolResult: 'ui/notifications/tool-result',
  toolCancelled: 'ui/notifications/tool-cancelled',
  hostContextChanged: 'ui/notifications/host-context-changed',
  sizeChanged: 'ui/notifications/size-changed',
  teardown: 'ui/resource-teardown',
  requestDisplayMode: 'ui/request-display-mode',
  updateModelContext: 'ui/update-model-context',
  callTool: 'tools/call',
  readResource: 'resources/read',
  ping: 'ping',
} as const;

export type DisplayMode = 'inline' | 'fullscreen';

export type Json = Record<string, unknown>;

/** The result of a tool, as the host passes it on. */
export interface ToolResult {
  content: Json[];
  structuredContent: Json | null;
  isError: boolean;
}

/** What the model learns of the selection. An empty one takes back the last. */
export interface ModelContext {
  content: { type: 'text'; text: string }[];
  structuredContent: Json;
}

export const isObject = (value: unknown): value is Json => typeof value === 'object' && value !== null && !Array.isArray(value);

/** The objects of a list, or none when it is no list. */
export const objectsOf = (value: unknown): Json[] => (Array.isArray(value) ? value.filter(isObject) : []);

export const textOf = (value: unknown): string | null => (typeof value === 'string' ? value : null);

export function toToolResult(value: unknown): ToolResult {
  const result = isObject(value) ? value : {};
  return {
    content: objectsOf(result['content']),
    structuredContent: isObject(result['structuredContent']) ? result['structuredContent'] : null,
    isError: result['isError'] === true,
  };
}
