# PowerSharp.Ai

AI function tool set and model-powered features (deck generation, alt text, speaker notes, translation, review) built on `Microsoft.Extensions.AI` abstractions. You supply the chat client; PowerSharp contains no vendor-specific client.

> **Status: pre-release.** The tool functions, the sessions and the features that need a model of your own (deck generation, alternative texts, speaker notes, translation, summaries, review, questions, embeddings and captions) are here; the API can still change.

## Install

```shell
dotnet add package PowerSharp.Ai
```

## Sample

<!-- snippet-context
using Microsoft.Extensions.AI;
static IChatClient client = null!;
-->

```csharp
using Microsoft.Extensions.AI;
using PowerSharp.Ai;

using var session = new PresentationSession();
await session.CreateAsync("Plan");

// The tools are AIFunction objects for any IChatClient that supports function calling.
var options = new ChatOptions { Tools = [.. PowerSharpTools.Create(new ToolsetOptions { Session = session })] };
```

A session holds the open decks. `ToolsetOptions.Approval` asks for approval before a change that takes something away.

The features of `PresentationAssistant` take your `IChatClient` themselves:

```csharp
GenerationResult made = await PresentationAssistant.GenerateAsync("Five slides about our second shop", sources: null, template: null, new GenerateOptions { Client = client });
made.Presentation.Save("shop.pptx");
```

The guide `docs/guides/ai-features.md` in the repository shows all of them, with their limits and what they send to the model.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
