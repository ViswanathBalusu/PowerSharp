import { HttpAgent } from '@ag-ui/client';
import { ApiError } from '../api/problem';
import { AGENT_PATH, isLast, toAgentEvent, toRunInput, type AgentEvent, type AgentRequest, type AgentTransport, type Send } from './AgentTransport';
import { broken } from './FetchSseTransport';

/** The default transport: the official AG-UI client (FR-AGT-402). */
export class AgUiClientTransport implements AgentTransport {
  constructor(private readonly send: Send) {}

  async run(request: AgentRequest, onEvent: (event: AgentEvent) => void, signal: AbortSignal): Promise<void> {
    signal.throwIfAborted();
    const { threadId, messages, state, ...parameters } = toRunInput(request);
    // The client wraps what fetch throws, so the refusal of the server is kept here.
    let refusal: unknown = null;
    const agent = new HttpAgent({
      url: AGENT_PATH,
      threadId,
      initialMessages: messages,
      initialState: state,
      fetch: async (url, init) => {
        try {
          return await this.send(url, init);
        } catch (error) {
          refusal = error;
          throw error;
        }
      },
    });
    const abortController = new AbortController();
    const abort = () => abortController.abort();
    signal.addEventListener('abort', abort, { once: true });
    let isOver = false;
    let failure: unknown = null;
    try {
      await agent.runAgent(
        { ...parameters, abortController },
        {
          onEvent: ({ event }) => {
            // After an abort the client itself makes up the end of the run.
            const mapped = isOver || signal.aborted ? null : toAgentEvent(event as unknown as Record<string, unknown>);
            if (mapped === null) return;
            isOver = isLast(mapped);
            onEvent(mapped);
          },
        },
      );
    } catch (error) {
      failure = error;
    } finally {
      signal.removeEventListener('abort', abort);
    }
    if (isOver) return;
    if (signal.aborted) throw new DOMException('Stopped.', 'AbortError');
    if (refusal instanceof ApiError) throw refusal;
    throw failure instanceof ApiError ? failure : broken();
  }
}
