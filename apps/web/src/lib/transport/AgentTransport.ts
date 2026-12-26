import type { AgentUiState, ClientState, ResumeEntry } from '../api/types';
import { t } from '../i18n/t';
import { BASIC_CATALOG, questionTextOf } from '../interactions/a2uiActions';
import type { PatchOperation } from '../state/patch';

/** A message as the app sends it. The server keeps the conversation and takes only the IDs of what it has (spec 41 section 6.2). */
export type OutgoingMessage =
  | { id: string; role: 'user'; text: string; uploads: string[] }
  | { id: string; role: 'assistant' }
  | { id: string; role: 'tool'; toolCallId: string };

/** One request to the agent: the last message is new, or `resume` answers the open questions of the run. */
export interface AgentRequest {
  workspaceId: string;
  threadId: string;
  runId: string;
  messages: OutgoingMessage[];
  /** What the person looks at. */
  client: ClientState;
  resume?: ResumeEntry[];
}

/** What the agent does, in the order in which it happens. The last event is `finished` or `failed`. */
export type AgentEvent =
  | { type: 'started' }
  | { type: 'textStarted'; messageId: string }
  | { type: 'text'; messageId: string; delta: string }
  | { type: 'textEnded'; messageId: string }
  | { type: 'toolStarted'; toolCallId: string; name: string; messageId: string }
  | { type: 'toolArguments'; toolCallId: string; delta: string }
  | { type: 'toolResult'; toolCallId: string; messageId: string; content: string; isError: boolean }
  | { type: 'state'; state: AgentUiState }
  | { type: 'patch'; patch: PatchOperation[] }
  /** What a question says, as plain text, for a kind of question that the app does not know. */
  | { type: 'questionText'; interactionId: string; text: string }
  | { type: 'finished'; outcome: 'success' | 'interrupt' | 'cancelled' }
  | { type: 'failed'; code: string; message: string; hint: string | null };

/** The only way in which the app talks to the agent (FR-AGT-402). */
export interface AgentTransport {
  /**
   * Runs one segment. The promise ends after the last event. It is rejected with an ApiError when the server refuses the request or the stream breaks off, and with an
   * AbortError after `signal`.
   */
  run(request: AgentRequest, onEvent: (event: AgentEvent) => void, signal: AbortSignal): Promise<void>;
}

/** Sends a request with the token of the person, and throws an ApiError for a refusal. */
export type Send = (path: string, init: RequestInit) => Promise<Response>;

export const AGENT_PATH = '/agui';

type Json = Record<string, unknown>;

/** The request in the form of AG-UI 1.0. */
export function toRunInput(request: AgentRequest) {
  return {
    threadId: request.threadId,
    runId: request.runId,
    messages: request.messages.map((message) => {
      switch (message.role) {
        case 'user':
          return {
            id: message.id,
            role: 'user' as const,
            content:
              message.uploads.length === 0
                ? message.text
                : [
                    ...(message.text === '' ? [] : [{ type: 'text' as const, text: message.text }]),
                    ...message.uploads.map((value) => ({ type: 'document' as const, source: { type: 'file' as const, provider: 'powersharp', value } })),
                  ],
          };
        case 'assistant':
          return { id: message.id, role: 'assistant' as const, content: '' };
        case 'tool':
          return { id: message.id, role: 'tool' as const, toolCallId: message.toolCallId, content: '' };
      }
    }),
    state: { client: request.client },
    tools: [],
    context: [],
    forwardedProps: { powersharp: { workspaceId: request.workspaceId, a2ui: [BASIC_CATALOG] } },
    ...(request.resume === undefined ? {} : { resume: request.resume }),
  };
}

const text = (value: unknown): string => (typeof value === 'string' ? value : '');

/** One event of AG-UI as an event of the app, or null for one that the app has no use for. */
export function toAgentEvent(event: Json): AgentEvent | null {
  const messageId = text(event['messageId']);
  const toolCallId = text(event['toolCallId']);
  const details = (event['metadata'] as { powersharp?: Json } | undefined)?.powersharp;
  switch (event['type']) {
    case 'RUN_STARTED':
      return { type: 'started' };
    case 'TEXT_MESSAGE_START':
      return { type: 'textStarted', messageId };
    case 'TEXT_MESSAGE_CONTENT':
      return { type: 'text', messageId, delta: text(event['delta']) };
    case 'TEXT_MESSAGE_END':
      return { type: 'textEnded', messageId };
    case 'TOOL_CALL_START':
      return { type: 'toolStarted', toolCallId, name: text(event['toolCallName']), messageId: text(event['parentMessageId']) };
    case 'TOOL_CALL_ARGS':
      return { type: 'toolArguments', toolCallId, delta: text(event['delta']) };
    case 'TOOL_CALL_RESULT':
      return { type: 'toolResult', toolCallId, messageId, content: text(event['content']), isError: details?.['isError'] === true };
    case 'STATE_SNAPSHOT':
      return { type: 'state', state: event['snapshot'] as AgentUiState };
    case 'STATE_DELTA':
      return { type: 'patch', patch: event['delta'] as PatchOperation[] };
    case 'ACTIVITY_SNAPSHOT': {
      const question = questionTextOf(event['activityType'], event['content']);
      return question === null ? null : { type: 'questionText', ...question };
    }
    case 'RUN_FINISHED': {
      const outcome = text((event['outcome'] as Json | undefined)?.['type']);
      return { type: 'finished', outcome: outcome === 'interrupt' || outcome === 'cancelled' ? outcome : 'success' };
    }
    case 'RUN_ERROR':
      return { type: 'failed', code: text(event['code']) || 'RUN', message: text(event['message']) || t('error.run'), hint: text(details?.['hint']) || null };
    default:
      return null;
  }
}

export const isLast = (event: AgentEvent): boolean => event.type === 'finished' || event.type === 'failed';
