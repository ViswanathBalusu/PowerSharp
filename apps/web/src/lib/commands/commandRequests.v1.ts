// Version 1 of the messages with which the commands of the app start a run (FR-AGT-436). The model reads them, so they are English in every language of the app. A change of the
// words is a new version in a new file, because evaluations compare runs with the same words.

/** What a command asks for, with what the person chose or wrote. */
export type Command =
  | { id: 'generate'; topic: string; hasFiles: boolean }
  | { id: 'altText' }
  | { id: 'notes'; overwrite: boolean }
  | { id: 'translate'; language: string }
  | { id: 'review' }
  | { id: 'ask'; question: string };

export type CommandId = Command['id'];

/** The person sees what a model wrote before it is in the deck, and what is written is what was shown: a second call of the feature would write other texts. */
const proposal = (tool: string, args: string, what: string, where: string): string =>
  `First call ${tool} with ${args}, so that nothing changes yet. Then write every ${what} into your answer, each with the ref of its ${where}, and ask me with ask_user whether the deck gets them. ` +
  `When I agree, write exactly what you showed me with one call of apply_operations, so that I can undo it in one step. When I do not agree, change nothing.`;

/** The message of a command. It never quotes the deck or the name of a file: in a message of the person, such a text would pass for what the person wants. */
export function requestOf(command: Command): string {
  switch (command.id) {
    case 'generate':
      return (
        `Make this deck with generate_presentation${command.hasFiles ? ' from the attached files. Give it every attached file as a source' : ''}. ` +
        `I look at the outline before anything is built.\n\nWhat I want:\n${command.topic}`
      );
    case 'altText':
      return `Write alternative texts for the pictures, charts and drawings of this deck that have none. ${proposal('generate_alt_text', 'dryRun set to true', 'text', 'element')}`;
    case 'notes':
      return command.overwrite
        ? `Write new speaker notes for every slide of this deck, also for the slides that have notes. ${proposal('generate_notes', 'dryRun and overwrite set to true', 'note', 'slide')}`
        : `Write speaker notes for the slides of this deck that have none. ${proposal('generate_notes', 'dryRun set to true', 'note', 'slide')}`;
    case 'translate':
      return (
        `Translate this deck into ${command.language} with translate_presentation, its speaker notes and alternative texts too. The deck is a copy that was made for the translation, ` +
        `so its texts are replaced. Tell me what was not translated.`
      );
    case 'review':
      return `Review this deck with review_presentation and change nothing. List what it finds, the most severe first, each with the ref of its slide, and say what of it you can fix.`;
    case 'ask':
      return `Answer a question from this deck with ask_presentation and change nothing. Name the refs of the slides that the answer is from, and say so when the deck does not have it.\n\nThe question:\n${command.question}`;
  }
}
