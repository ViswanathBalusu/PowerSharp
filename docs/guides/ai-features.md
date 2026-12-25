# Features that use a model

`PresentationAssistant` in `PowerSharp.Ai` makes, describes, translates and checks presentations with a model of your choice. You bring the client; the package contains none and opens no connection.

The program of this guide is [samples/Ai/AiFeatures](../../samples/Ai/AiFeatures/Program.cs). It runs every feature twice, with a fake client and with a real one, and the samples job compares what it prints. It works without a network.

```bash
dotnet run --project samples/Ai/AiFeatures -c Release
```

| You want | Method | Changes your presentation |
|---|---|---|
| A new presentation from a request and sources | `GenerateAsync` | No, makes a new one |
| Alternative texts for pictures, charts and diagrams | `GenerateAltTextAsync` | Yes |
| Speaker notes | `GenerateNotesAsync` | Yes |
| The presentation in another language | `TranslateAsync` | No, makes a new one, unless you set `InPlace` |
| A summary that names its slides | `SummarizeAsync` | No |
| Criticism, with operations that solve it | `ReviewAsync` | No |
| An answer to a question about the content | `AskAsync` | No |
| Vectors for a search index | `EmbedChunksAsync` | No |
| Captions for a video | `CaptionTrackCollection.GenerateAsync` with `SpeechCaptionGenerator` | Yes |

A model that works on a deck with tools, step by step, is another thing: see [Tools for models](ai-tools.md).

<!-- snippet-context
using Microsoft.Extensions.AI;
using PowerSharp;
using PowerSharp.Ai;
using PowerSharp.Media;
using PowerSharp.Privacy;
using System.Net.Http;
#pragma warning disable PSEXP001, MEAI001 // the speech captions are experimental
static Presentation deck = null!;
static IChatClient client = null!;
static HttpClient http = null!;
static VideoFrame video = null!;
static ISpeechToTextClient speech = null!;
static void Print(string line) { }
static IEmbeddingGenerator<string, Embedding<float>> generator = null!;
sealed class AskThePerson : IApprovalHandler { public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken) => default; }
-->

## The client

### A fake one for tests

The features need nothing but an `IChatClient`, so a test can answer in place of the model. The name of the JSON Schema in the request says what is asked:

<!-- snippet: fragment -->
```csharp
internal static string Answer(string? schema, string question)
{
    return schema switch
    {
```

<!-- snippet: fragment -->
```csharp
using (var model = new FakeModel())
using (var embeddings = new FakeEmbeddings())
```

The clock is an option too (`TimeProvider`), so a test gets the same file every time.

### A real one

Most providers have a package with an `IChatClient`. Take it, and give it to the features. When there is none, a small class is enough; the sample has one for servers with the chat completions interface, which many servers for local models offer:

<!-- snippet: fragment -->
```csharp
internal sealed class CompletionsClient(HttpClient http, string model) : IChatClient
```

<!-- snippet: fragment -->
```csharp
using (var model = new CompletionsClient(http, "example-model"))
using (var embeddings = new EmbeddingsClient(http, "example-embeddings"))
```

In the sample a handler inside the program answers the HTTP requests, so what you see there is the client at work and not the quality of a model. Leave out the handler and set the address and the key of your server to try one.

- The features ask for answers in a JSON Schema and check them. A wrong answer goes back to the model with the errors, `MaxRepairs` times. Set `SendResponseFormat` to `false` for a client that does not take a schema.
- `Profile = AiPromptProfile.Compact` makes shorter prompts for small models.
- Alternative texts always need a model that reads images. `ReviewAsync` and `GenerateAsync` send images too, unless you set `IncludeImage` to `false`.

## Make a presentation

```csharp
var options = new GenerateOptions
{
    Client = client,
    Density = ContentDensity.Brief,
    ApproveOutline = static (outline, cancellationToken) =>
    {
        Print($"outline: {string.Join(", ", outline.Slides.Select(static slide => slide.Title))}");
        return ValueTask.FromResult(OutlineDecision.Approved);
    },
};
GenerationSource[] sources = [new("The second shop opens in May.") { Name = "report.md" }];
GenerationResult made = await PresentationAssistant.GenerateAsync("A short plan for our second shop", sources, template: null, options);
```

1. The model plans an outline within the limits of `Density`: 6 slides with 3 bullets, 12 with 5 or 20 with 8. `MaxSlides` replaces the number of slides.
2. `ApproveOutline` shows the outline to a person, who can approve, change or refuse it (`OutlineDecision`). Without it the outline is built at once.
3. The builder makes the slides with the layouts of your template, or of the built-in one.
4. The model looks at the finished slides and at the findings of the linter, and corrects them, at most `MaxReviewRounds` times. The result has what the linter still finds.

The request is what your user wants, and the model follows it. Put texts of other people into the sources, which are only data to it. Sources larger than `MaxSourceTokens` are cut to the parts that share words with the request; `OmittedSourceParts` says how many are missing. A model can still state things that no source has, so somebody should read the result.

Pictures appear only when you set `Resources`, and only those that your resolver gives out; `MissingImages` has the others. The model chooses the addresses, and an address can carry text of your sources to its server. Let the resolver open only hosts that you know.

## Alternative texts

```csharp
AltTextResult texts = await PresentationAssistant.GenerateAltTextAsync(deck, new AltTextOptions { Client = client, MaxLength = 120 });
```

Elements that have a text or are marked as decorative are left alone. The model gets a picture of each other element and the text of its slide. A chart that the builder made has a text from its numbers already. See [Accessibility](accessibility.md) for the rest of the work on an accessible presentation.

## Speaker notes

```csharp
var options = new NotesOptions
{
    Client = client,
    TargetWords = 60,
    Sources = ["The second shop opens in May."],
    Approval = new AskThePerson(),
    Disclosure = new ProvenanceDisclosureHook(),
};
NotesResult notes = await PresentationAssistant.GenerateNotesAsync(deck, options);
```

Slides that have notes are left out unless you set `Overwrite`.

## Translate

```csharp
TranslationResult german = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client });
using Presentation translated = german.Presentation;
```

The translation keeps the formatting of each part of a paragraph, and covers the text of shapes, tables, charts and SmartArt diagrams, notes and alternative texts. Text that no longer fits is made smaller; `Findings` has what still does not fit.

**Some texts of charts are out of reach**: those of a chart with its data in another workbook, of shapes drawn on a chart and of data labels with a text of their own. `NotTranslated` lists these charts, so that you can translate them yourself.

## Summarize, review and ask

```csharp
var options = new SummaryOptions { Client = client, MaxStatements = 3, Redactor = new PatternRedactor() };
SummaryResult summary = await PresentationAssistant.SummarizeAsync(deck, options);
```

```csharp
ReviewResult review = await PresentationAssistant.ReviewAsync(deck, new ReviewOptions { Client = client, MaxFindings = 5 });
```

```csharp
var options = new AskOptions { Client = client, EmbeddingGenerator = generator, Profile = AiPromptProfile.Compact };
AnswerResult answer = await PresentationAssistant.AskAsync(deck, "How many people do we train?", options);
```

Each statement of a summary or an answer names the slides that it comes from, and the names are checked. The findings of a review have operations that were tried on a copy. Nothing is applied until you do it.

## Embeddings

```csharp
IReadOnlyList<EmbeddedChunk> chunks = await PresentationAssistant.EmbedChunksAsync(deck, generator, new EmbedChunksOptions { Normalize = true });
```

Each chunk has its text, the refs of its elements and its vector, ready for the index of your choice.

## Captions

```csharp
CaptionTrack track = await video.Captions.GenerateAsync(new SpeechCaptionGenerator(speech), new CaptionGenerationRequest { Label = "English", Language = "en-US" });
```

`speech` is an `ISpeechToTextClient` that says when each piece of text is spoken; without times there are no captions. It gets the embedded video as it is. That interface is still experimental, and so `SpeechCaptionGenerator` is too: turn off the diagnostics `MEAI001` and `PSEXP001` where you use them.

## See the changes before they are made

`DryRun` runs the feature on a copy. The model is asked and paid for all the same, and `Changes` lists what would change:

```csharp
NotesResult preview = await PresentationAssistant.GenerateNotesAsync(deck, new NotesOptions { Client = client, DryRun = true });
```

`Approval` asks before the presentation changes, with the operations and the result of a trial:

<!-- snippet: fragment -->
```csharp
internal sealed class AskThePerson : IApprovalHandler
{
    public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
```

After a refusal the presentation is as before, and the exception has the cause `AiFailureCause.Refused`. The time that the person needs does not count against the budget. Features that make a new presentation do not ask; you decide what to do with it.

## Say that a model did it

Every result lists its changes, with the element, the kind, the feature, the model and the time. `ProvenanceDisclosureHook` writes them into the presentation, where [checks for content of a model](provenance-and-ai-disclosure.md) find them. Your own `IAiDisclosureHook` can do more, such as a mark on the slide.

## Limits and failures

```csharp
var options = new NotesOptions { Client = client, Overwrite = true, Budget = new AiBudget { MaxCalls = 1, MaxDuration = TimeSpan.FromMinutes(1) } };
```

<!-- snippet: fragment -->
```csharp
catch (PowerSharpAiException exception) when (exception.Cause == AiFailureCause.Budget)
```

A run stops at the first limit of its `AiBudget`. `PartialResult` then has what is finished: notes that are written, a translated copy with the rest in the old language, or a presentation without its review. With `Approval` or `DryRun` nothing is written in part. `Usage` has the calls and the tokens, also of a run that failed.

## What leaves your program

The features send the text of the slides that they work on, and often images of them, to the client that you give them, and to nobody else.

`Redactor = new PatternRedactor()` replaces e-mail addresses, telephone numbers and numbers of payment cards by placeholders before a call, and puts them back into the answer. `EmbedChunksOptions` has the option too. It does **not** cover

- **images**: a picture of a slide shows the address that the text no longer has. Set `IncludeImage` to `false` for a review or a generation; alternative texts cannot be made without images,
- **captions**: the speech client gets the whole recording,
- **the chat of the agent host** (`PowerSharp.Agents`) and the [tools](ai-tools.md): there the model reads the deck itself,
- names and everything else that no pattern finds. Write an `IRedactor` for the words that you know.

The text of a presentation can hold sentences that are written for your model. The prompts mark it as data, and every change goes through the checks of the engine, but a model can still be talked into a wrong summary or a wrong text. Read what it wrote when the presentation came from somebody you do not know.

All prompts are [listed with their versions](../ai/prompts.md).
