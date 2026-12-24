import type { Problem } from './types';

/** A failure that a person can be shown: what happened, the code of the server and what to do (FR-AGT-415). */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly hint: string | null;
  readonly retryAfter: number | null;

  constructor(message: string, options: { status?: number; code?: string; hint?: string | null; retryAfter?: number | null } = {}) {
    super(message);
    this.name = 'ApiError';
    this.status = options.status ?? 0;
    this.code = options.code ?? (this.status === 0 ? 'NETWORK' : `HTTP ${this.status}`);
    this.hint = options.hint ?? null;
    this.retryAfter = options.retryAfter ?? null;
  }
}

const text = (value: unknown): string | null => (typeof value === 'string' && value !== '' ? value : null);

/** The first message of the error array of rejected operations or of an export, which says more than the title of the status. */
function firstError(errors: unknown): string | null {
  const first: unknown = Array.isArray(errors) ? errors[0] : null;
  return typeof first === 'object' && first !== null ? text((first as { message?: unknown }).message) : null;
}

/** Reads a problem document (RFC 9457). An answer that is none, such as one of a proxy, gives its status. */
export async function readProblem(response: Response): Promise<ApiError> {
  const seconds = Number(response.headers.get('Retry-After') ?? Number.NaN);
  const options = { status: response.status, retryAfter: Number.isFinite(seconds) && seconds >= 0 ? seconds : null };
  try {
    const problem = (await response.json()) as Partial<Problem> | null;
    if (typeof problem === 'object' && problem !== null) {
      const message = firstError(problem.errors) ?? text(problem.detail) ?? text(problem.title);
      if (message !== null) {
        return new ApiError(message, { ...options, code: text(problem.code) ?? undefined, hint: text(problem.hint) } as ConstructorParameters<typeof ApiError>[1]);
      }
    }
  } catch {
    // Not JSON.
  }
  return new ApiError('The server refused the request.', options);
}

/** Any thrown value as something to show. */
export function toApiError(error: unknown): ApiError {
  if (error instanceof ApiError) return error;
  if (error instanceof TypeError) {
    return new ApiError('The server cannot be reached.', { hint: 'Check that it is running and that you are online, then try again.' });
  }
  return new ApiError(error instanceof Error && error.message !== '' ? error.message : 'Something went wrong in the app.', { code: 'APP' });
}

export function isAbort(error: unknown): boolean {
  return error instanceof DOMException && error.name === 'AbortError';
}
