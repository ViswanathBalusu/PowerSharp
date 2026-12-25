// Says in words what a tool of the agent did (FR-AGT-404). The words come from the name of the tool and the numbers in its result, and never from the model.

import { capital, list, t, type MessageKey } from '../i18n/t';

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
    return call.isError ? { code: 'TOOL', message: t('error.tool'), hint: null } : null;
  }
  const { code, message, hint } = first as Json;
  return {
    code: typeof code === 'string' ? code : 'TOOL',
    message: typeof message === 'string' ? message : t('error.tool'),
    hint: typeof hint === 'string' && hint !== '' ? hint : null,
  };
}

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
  const KEYS = [
    ['created', 'changes.slidesCreated', 'changes.elementsCreated'],
    ['changed', 'changes.slidesChanged', 'changes.elementsChanged'],
    ['deleted', 'changes.slidesDeleted', 'changes.elementsDeleted'],
  ] as const;
  for (const [kind, ofSlides, ofElements] of KEYS) {
    const all = [...refs[kind]];
    const slides = all.filter((ref) => /^slide:\d+$/.test(ref));
    const elements = all.filter((ref) => /^slide:\d+\/shape:\d+/.test(ref));
    if (slides.length > 0) parts.push(t(ofSlides, { count: slides.length }));
    if (elements.length > 0) {
      const owners = new Set(elements.map((ref) => ref.split('/')[0]!));
      const where = owners.size === 1 ? name([...owners][0]!) : t('count.slides', { count: owners.size });
      parts.push(t(ofElements, { count: elements.length, where }));
    }
  }
  return parts.length === 0 ? t('changes.deck') : capital(list(parts));
}

function slideOf(call: ToolCall, name: SlideName): string {
  const args = parse(call.args);
  const ref = [args['slide'], args['ref'], args['target']].find((value) => typeof value === 'string');
  return typeof ref === 'string' && /^slide:\d+/.test(ref) ? name(ref.split('/')[0]!) : t('slide.some');
}

/** What is going on, and what was done. */
const WORDS: Record<string, [running: MessageKey, done: MessageKey | ((call: ToolCall, name: SlideName) => string)]> = {
  apply_operations: ['step.apply', changes],
  build_from_outline: [
    'step.build',
    (call) => {
      const { slides } = parse(call.result);
      return Array.isArray(slides) ? t('step.builtSlides', { count: slides.length }) : t('step.built');
    },
  ],
  describe_presentation: ['step.readDeck', 'step.readDeckDone'],
  describe_slide: ['step.readSlide', (call, name) => t('step.readSlideDone', { slide: slideOf(call, name) })],
  describe_template: ['step.readTemplate', 'step.readTemplateDone'],
  render_slide: ['step.lookSlide', (call, name) => t('step.lookSlideDone', { slide: slideOf(call, name) })],
  render_contact_sheet: ['step.lookAll', 'step.lookAllDone'],
  lint_presentation: ['step.lint', 'step.lintDone'],
  find_text: ['step.find', 'step.findDone'],
  measure_text: ['step.measure', 'step.measureDone'],
  get_schema: ['step.schema', 'step.schemaDone'],
  ask_user: ['step.ask', 'step.askDone'],
  update_plan: ['step.plan', 'step.planDone'],
  undo: ['step.undo', 'step.undoDone'],
  export_presentation: ['step.export', 'step.exportDone'],
  generate_presentation: ['step.write', 'step.writeDone'],
  generate_alt_text: ['step.altText', 'step.altTextDone'],
  generate_notes: ['step.notes', 'step.notesDone'],
  translate_presentation: ['step.translate', 'step.translateDone'],
  summarize_presentation: ['step.summarize', 'step.summarizeDone'],
  review_presentation: ['step.review', 'step.reviewDone'],
  ask_presentation: ['step.answer', 'step.answerDone'],
};

export function summarize(call: ToolCall, name: SlideName): string {
  const words = WORDS[call.name];
  const tool = call.name.replaceAll('_', ' ');
  const running = words === undefined ? t('step.other', { tool }) : t(words[0]);
  switch (statusOf(call)) {
    case 'running':
      return running;
    case 'done': {
      const done = words?.[1];
      return done === undefined ? t('step.otherDone', { tool }) : typeof done === 'string' ? t(done) : done(call, name);
    }
    case 'declined':
      return t('step.declined', { step: running });
    case 'ended':
      return t('step.ended', { step: running });
    case 'failed':
      return t('step.failed', { step: running });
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
