// Version 1 of the message that asks the agent to fix a finding (FR-AGT-431). The model reads it, so it is English in every language of the app. A change of the words is a new
// version in a new file, because evaluations compare runs with the same words.
import type { Finding } from '../api/types';

/**
 * It names the rule and the place, and it does not quote the message of the finding: that can hold text of the deck, and in a message of the person such a text would pass for what the
 * person wants. The agent reads it as a result of its own check.
 */
export function fixRequest(finding: Pick<Finding, 'ruleId' | 'title' | 'ref'>): string {
  return `Fix the finding ${finding.ruleId} (${finding.title}) at ${finding.ref}. Check the slide first, change only what the finding needs, and check again when you are done.`;
}
