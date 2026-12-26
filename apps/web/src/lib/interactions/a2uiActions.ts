// The surfaces of A2UI that the server sends next to its questions (FR-AGT-435, spec 41 section 6.6): their plain text, and the answer that a pressed button stands for.
import type { ResumeEntry } from '../api/types';

type Json = Record<string, unknown>;

/** The type of the activities that carry a surface. */
export const SURFACE_ACTIVITY = 'powersharp:a2ui';

/** The catalog whose components the surfaces use. A request that names it gets them (FR-AGT-215). */
export const BASIC_CATALOG = 'https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json';

const VERSION = '1.0';

const isObject = (value: unknown): value is Json => typeof value === 'object' && value !== null && !Array.isArray(value);

/** The question and the plain text of an activity. Null for anything else, and for a report, which has no question: the app has its own components for all reports. */
export function questionTextOf(activityType: unknown, content: unknown): { interactionId: string; text: string } | null {
  if (activityType !== SURFACE_ACTIVITY || !isObject(content)) return null;
  const { interactionId, text } = content;
  return typeof interactionId === 'string' && interactionId !== '' && typeof text === 'string' ? { interactionId, text } : null;
}

/** The plain text of a question without its title and message, which the card shows above it. */
export function withoutHeading(text: string, title: string, message: string | null): string {
  let rest = text;
  for (const line of [title, message ?? '']) {
    if (line !== '' && (rest === line || rest.startsWith(line + '\n'))) rest = rest.slice(line.length).trimStart();
  }
  return rest.trim();
}

/**
 * The answer that an `action` message of a renderer stands for, or null when it is none for this surface. An action answers only the question of its own surface; the server
 * checks the values like those of every answer (FR-AGT-303).
 */
export function toAnswer(message: unknown, surfaceId: string): ResumeEntry | null {
  if (!isObject(message) || message['version'] !== VERSION || !isObject(message['action'])) return null;
  const { name, surfaceId: from, context } = message['action'];
  if (from !== surfaceId || !isObject(context) || context['interactionId'] !== surfaceId) return null;
  if (name === 'powersharp.cancel') return { interruptId: surfaceId, status: 'cancelled' };
  if (name !== 'powersharp.resolve' || !Object.hasOwn(context, 'response')) return null;
  return { interruptId: surfaceId, status: 'resolved', payload: context['response'] };
}
