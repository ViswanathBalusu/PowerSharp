// Says in words what a tool of the agent did (FR-AGT-404). The words come from the name of the tool and the numbers in its result, and never from the model.

export interface ToolCall {
  id: string;
  name: string;
  /** The arguments as JSON, which may not be complete yet. */
  args: string;
  result: string | null;
  isError: boolean;
}

/** `declined`: the person said no; `ended`: the run was over first. Neither is a failure. */
export type ToolStatus = 'running' | 'done' | 'declined' | 'ended' | 'failed';

export function statusOf(call: ToolCall): ToolStatus {
  if (call.result === null) return 'running';
  const { status } = parse(call.result);
  if (status === 'declined') return 'declined';
  if (status === 'notExecuted' || status === 'interrupted') return 'ended';
  return call.isError || errorOf(call) !== null ? 'failed' : 'done';
}

type Json = Record<string, unknown>;

function parse(text: string | null): Json {
  try {
    const value: unknown = JSON.parse(text ?? '');
    return typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Json) : {};
  } catch {
    return {};
  }
}

/** The failure in the result of a tool, or null. */
export function errorOf(call: ToolCall): { code: string; message: string; hint: string | null } | null {
  const result = parse(call.result);
  const first = result['error'] ?? (Array.isArray(result['errors']) ? result['errors'][0] : null);
  if (typeof first !== 'object' || first === null) {
    return call.isError ? { code: 'TOOL', message: 'The tool failed.', hint: null } : null;
  }
  const { code, message, hint } = first as Json;
  return {
    code: typeof code === 'string' ? code : 'TOOL',
    message: typeof message === 'string' ? message : 'The tool failed.',
    hint: typeof hint === 'string' && hint !== '' ? hint : null,
  };
}

const count = (n: number, one: string, many = one + 's'): string => `${n} ${n === 1 ? one : many}`;

/** Names a slide for people. */
export type SlideName = (ref: string) => string;

function changes(call: ToolCall, name: SlideName): string {
  const { operations } = parse(call.result);
  const refs = { created: new Set<string>(), changed: new Set<string>(), deleted: new Set<string>() };
  for (const operation of Array.isArray(operations) ? (operations as Json[]) : []) {
    for (const [kind, set] of Object.entries(refs)) {
      const list = operation[kind];
      if (Array.isArray(list)) for (const ref of list) if (typeof ref === 'string') set.add(ref);
    }
  }
  const parts: string[] = [];
  for (const [kind, word] of [['created', 'added'], ['changed', 'changed'], ['deleted', 'deleted']] as const) {
    const all = [...refs[kind]];
    const slides = all.filter((ref) => /^slide:\d+$/.test(ref));
    const elements = all.filter((ref) => /^slide:\d+\/shape:\d+/.test(ref));
    if (slides.length > 0) parts.push(`${word} ${count(slides.length, 'slide')}`);
    if (elements.length > 0) {
      const owners = new Set(elements.map((ref) => ref.split('/')[0]!));
      const where = owners.size === 1 ? ` on ${name([...owners][0]!)}` : ` on ${count(owners.size, 'slide')}`;
      parts.push(`${word} ${count(elements.length, 'element')}${where}`);
    }
  }
  const text = parts.join(', ');
  return text === '' ? 'Changed the deck' : text[0]!.toUpperCase() + text.slice(1);
}

function slideOf(call: ToolCall, name: SlideName): string {
  const args = parse(call.args);
  const ref = [args['slide'], args['ref'], args['target']].find((value) => typeof value === 'string');
  return typeof ref === 'string' && /^slide:\d+/.test(ref) ? name(ref.split('/')[0]!) : 'a slide';
}

/** What is going on, and what was done. */
const WORDS: Record<string, [running: string, done: (call: ToolCall, name: SlideName) => string]> = {
  apply_operations: ['Changing the deck', changes],
  build_from_outline: [
    'Preparing a deck from an outline',
    (call) => {
      const { slides } = parse(call.result);
      return Array.isArray(slides) ? `Built ${count(slides.length, 'slide')} from the outline` : 'Built the deck from the outline';
    },
  ],
  describe_presentation: ['Reading the deck', () => 'Read the deck'],
  describe_slide: ['Reading a slide', (call, name) => `Read ${slideOf(call, name)}`],
  describe_template: ['Reading the template', () => 'Read the template'],
  render_slide: ['Looking at a slide', (call, name) => `Looked at ${slideOf(call, name)}`],
  render_contact_sheet: ['Looking at all slides', () => 'Looked at all slides'],
  lint_presentation: ['Checking the deck', () => 'Checked the deck'],
  find_text: ['Searching the text', () => 'Searched the text'],
  measure_text: ['Measuring text', () => 'Measured text'],
  get_schema: ['Looking up how to make a change', () => 'Looked up how to make a change'],
  ask_user: ['Asking you', () => 'Asked you'],
  undo: ['Taking back a change', () => 'Took back a change'],
  export_presentation: ['Exporting the deck', () => 'Exported the deck'],
};


export function summarize(call: ToolCall, name: SlideName): string {
  const words = WORDS[call.name];
  const plain = call.name.replaceAll('_', ' ');
  switch (statusOf(call)) {
    case 'running':
      return words?.[0] ?? `Using ${plain}`;
    case 'done':
      return words?.[1](call, name) ?? `Used ${plain}`;
    case 'declined':
      return `${words?.[0] ?? `Using ${plain}`}: you did not want this`;
    case 'ended':
      return `${words?.[0] ?? `Using ${plain}`}: the run ended first`;
    case 'failed':
      return `${words?.[0] ?? `Using ${plain}`} did not work`;
  }
}

const SHOWN = 8_000;

/** The JSON of a call for people who want to see it: indented, and cut when it is long. */
export function details(json: string): string {
  let text = json;
  try {
    text = JSON.stringify(JSON.parse(json), null, 2);
  } catch {
    // Not complete yet, or no JSON.
  }
  return text.length > SHOWN ? text.slice(0, SHOWN) + '\n…' : text;
}
