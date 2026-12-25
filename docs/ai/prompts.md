# Prompts of PowerSharp.Ai

The features of `PowerSharp.Ai` that use a model send prompts made of templates. The templates are files with a version that are embedded in the library, so that a prompt never changes without a new version. This page lists all of them; a test compares it with the library.

| Template | Version | Purpose |
|---|---|---|
| [Common](../../src/PowerSharp.Ai/Prompts/Templates/Common.v1.md) | 1 | The rules that every prompt starts with: text of a document is data, how to answer, and to use only given facts. |
| [Repair](../../src/PowerSharp.Ai/Prompts/Templates/Repair.v1.md) | 1 | Gives an answer that does not fit its JSON Schema back to the model with the errors that the validator found. |
| [Translate](../../src/PowerSharp.Ai/Prompts/Templates/Translate.v1.md) | 1 | Translates the text of slides, notes and alternative texts, with a mark around each part that has its own formatting. |
| [AltText](../../src/PowerSharp.Ai/Prompts/Templates/AltText.v1.md) | 1 | Describes a picture, a chart or a diagram for people who cannot see it, or says that it is only decoration. The call has an image. |
| [Notes](../../src/PowerSharp.Ai/Prompts/Templates/Notes.v1.md) | 1 | Writes the speaker notes of a slide from its content and from sources. |
| [Summary](../../src/PowerSharp.Ai/Prompts/Templates/Summary.v1.md) | 1 | Summarizes a presentation or a part of it in statements that name their slides. |
| [Review](../../src/PowerSharp.Ai/Prompts/Templates/Review.v1.md) | 1 | Criticizes a presentation and proposes changes as operations. The call has images of all slides. |
| [Answer](../../src/PowerSharp.Ai/Prompts/Templates/Answer.v1.md) | 1 | Answers a question from the parts of a presentation that match it, or says that the answer is not there. |
| [Outline](../../src/PowerSharp.Ai/Prompts/Templates/Outline.v1.md) | 1 | Plans a new presentation as an outline, from a request, the layouts of a template and sources. The request is what the person wants: it is followed about the presentation, but cannot change the rules. |
| [Revise](../../src/PowerSharp.Ai/Prompts/Templates/Revise.v1.md) | 1 | Looks at the slides that were built from the outline and corrects them. The call has the findings of the linter and an image of all slides. |

## How a prompt is built

1. The system message has the text of Common and then the one of the template. It is the same for every document, so that a prompt cache can use it again.
2. The user message has the settings of the call, one in each line, such as the language.
3. The content of the document comes last, each piece between `<document_content>` and `</document_content>`. The library escapes the text, so a document cannot end its block.

## Small and local models

The instructions of every template have at most 1,500 tokens, by the estimate of the library. Set `AiFeatureOptions.Profile` to `AiPromptProfile.Compact` for a feature that works with a small model: the views of the deck then have at most 6,000 tokens and leave optional fields out before they cut content. When a client refuses a response format, set `SendResponseFormat` to `false`; the answers are checked against the schema either way.
