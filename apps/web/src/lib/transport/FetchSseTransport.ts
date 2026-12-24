import { ApiError, isAbort, toApiError } from '../api/problem';
import { t } from '../i18n/t';
import { readEvents } from '../state/sse';
import { AGENT_PATH, isLast, toAgentEvent, toRunInput, type AgentEvent, type AgentRequest, type AgentTransport, type Send } from './AgentTransport';

/** The transport without a package: a streaming fetch and the parser of server-sent events of this repository. */
export class FetchSseTransport implements AgentTransport {
  constructor(private readonly send: Send) {}

  async run(request: AgentRequest, onEvent: (event: AgentEvent) => void, signal: AbortSignal): Promise<void> {
    const response = await this.send(AGENT_PATH, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'text/event-stream' },
      body: JSON.stringify(toRunInput(request)),
      signal,
    });
    try {
      if (response.body !== null) {
        for await (const { data } of readEvents(response.body)) {
          const event = toAgentEvent(JSON.parse(data) as Record<string, unknown>);
          if (event === null) continue;
          onEvent(event);
          if (isLast(event)) return;
        }
      }
    } catch (error) {
      if (isAbort(error) || signal.aborted) throw new DOMException('Stopped.', 'AbortError');
      throw error instanceof TypeError ? broken() : toApiError(error);
    }
    throw broken();
  }
}

export const broken = () =>
  new ApiError(t('error.runBroke'), { code: 'NETWORK', hint: t('error.runBrokeHint') });
