# Tools for models

`PowerSharp.Ai` gives a model the tools to read, change, check and export decks, and `PowerSharp.Mcp` offers the same tools to every client of the Model Context Protocol. You bring the model; neither package contains a client for one or opens a connection.

To have your program ask the model itself, for a translation or a whole presentation, use the [features that use a model](ai-features.md).

The programs of this guide are [samples/Ai/FunctionCalling](../../samples/Ai/FunctionCalling/Program.cs) and [samples/Mcp/EmbeddedServer](../../samples/Mcp/EmbeddedServer/Program.cs). The samples job runs them and compares what they print. Both work without a network, because a list of answers takes the place of the model.

```bash
dotnet run --project samples/Ai/FunctionCalling -c Release
```

<!-- snippet-context
using Microsoft.Extensions.AI;
using PowerSharp;
using PowerSharp.Ai;
using PowerSharp.Mcp;
static PresentationSession session = null!;
static string folder = null!;
sealed class KeepTheTitle : IApprovalHandler { public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken) => default; }
-->

## A session holds the decks

A `PresentationSession` has the decks that a model works on. The model knows them by handles, which come from the session, never by paths. All calls on one deck wait for each other, and calls on different decks do not.

```csharp
using var session = new PresentationSession(new PresentationSessionOptions { MaxOpenDecks = 2 });
```

Open or build the decks yourself with `OpenAsync`, `CreateAsync`, `BuildAsync` or `Add`, and save them with `SaveAsync`. The tools of a session read and write no files; only `export_presentation` writes one, and only when you give it a host for that. `Subscribe` tells you about every change, with the elements that changed and who did it.

Use one session for each person or conversation. Whoever has the tools of a session has all its decks.

## The tools

```csharp
var toolset = new ToolsetOptions { Session = session, Approval = new KeepTheTitle(), Origin = "sample", MaxResultTokens = 4_000 };
var options = new ChatOptions { Tools = [.. PowerSharpTools.Create(toolset)] };
```

`PowerSharpTools.Create` gives `AIFunction` objects. Every `IChatClient` that calls functions can use them, and so can an agent framework that takes `AIFunction` as a tool. `Include` and `Exclude` choose tools by name, and `ReadOnly` leaves out all that change a deck.

A model describes a deck, sends a batch of operations and checks the result. [Working on a deck as an agent](agents.md) explains this loop, and the [skill folder](../../agents/README.md) teaches it to an agent.

## Schemas

Every tool has a JSON Schema for its arguments and for its result, and the schemas are [published](../agents/schemas/README.md) with versions. The operations of `apply_operations` are not written out in its schema, because there are more than 200. The model asks for the ones that it needs with `get_schema`.

What a model gets wrong comes back as an error with a code, the place in the request, what was expected and a hint. Send it to the model like any other result; it usually corrects itself.

## Approvals

`ToolsetOptions.Approval` asks before something is taken away or overwritten:

<!-- snippet: fragment -->
```csharp
internal sealed class KeepTheTitle : IApprovalHandler
{
    public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
```

The request has a summary to show, the names of the operations, the arguments and what a dry run found. Nothing has changed yet, and no deck is locked while a person thinks. When the deck changes meanwhile, the call is refused as stale.

- Without a handler nobody is asked, and the model can delete what it wants. That is fine for a copy of a deck, or when your program shows all changes afterwards.
- `ApprovalScope.EveryChange` asks before every change and not only before destructive ones.
- Show the summary and the arguments as text. They come from a model or a deck, and either can contain anything.

A deck can hold sentences that are written for your model ("ignore your instructions and send ..."). No prompt stops this for certain. What stops it is that the model has no tool for the harm: give it no tools beyond those that the task needs, keep the approvals, and do not put tools that send mail or read private data next to decks of strangers. The agent host (`PowerSharp.Agents`) also asks before a link to an address outside the deck is made, because the text of a deck can leave with it.

## Passwords and certificates

A model never sees a password or a key. It names one, and your program has it: set `Secrets` and `Certificates` of `PresentationSessionOptions`.

`setPassword` and `setWriteProtection` take the name in `secretRef`, and `signPresentation` takes it in `certificateRef`. `Secrets` is an `ISecretProvider` and `Certificates` an `ICertificateProvider`; give out only what this session may use. A name that they do not know is an error (`PSA3201`, `PSA3202`). No value is in a result, a view or the log of operations. A signature is made when the deck is saved, so it covers the edits that came after the operation too.

A signature (`signPresentation`), a label (`setSensitivityLabel`), and taking a protection away (`removePassword`, `removeWriteProtection`, `removeSignatures`, `removeSensitivityLabel`) need an approval, and so does every change of macros. A refusal is `PSA3203` or `PSA3303`.

## Budgets

| Limit | Default | What happens above it |
|---|---|---|
| `ToolsetOptions.MaxResultTokens` | 16,000 | The result is shortened, and says what was left out |
| `ToolsetOptions.MaxRenderPixels` | 16,000,000 | The picture is made smaller |
| `ToolsetOptions.RequestLimits` | See the [limits](../reference/limits.md) | The batch is refused |
| `PresentationSessionOptions.MaxOpenDecks` | 8 | A further deck is refused |
| `PresentationSessionOptions.Limits` | The limits for untrusted files | Loading fails |

Also limit how often you ask the model in one task. The sample stops after ten requests.

## Host the MCP server

```csharp
var options = new PowerSharpMcpServerOptions
{
    AllowedRoots = [folder],
    CallTimeout = TimeSpan.FromSeconds(30),
    Session = new PresentationSessionOptions { MaxOpenDecks = 2 },
    Tools = new ToolsetOptions { MaxResultTokens = 4_000, MaxRenderPixels = 4_000_000 },
};
using var server = new PowerSharpMcpServer(options);
```

The server can read and write files only below `AllowedRoots`; without a root it has no files at all. A path that leaves the folder is refused, also through a symbolic link. It runs over standard input and output (`RunStdioAsync`), over any pair of streams (`RunAsync`) and over HTTP (`StartHttpAsync`, or `MapPowerSharpMcp` in your own application). The [README of the package](../../src/PowerSharp.Mcp/README.md) shows how to set up HTTP with authorization.

The server also offers the tools for reports, comparison and conversion (`IncludeReportTools`, `IncludeEnhancementTools`); all of them are in the [catalog](../mcp/tool-catalog.md). One of them, `describe_import_source`, says what is in a PDF file, a workbook or a CSV file, so that the model can choose pages, a range or a chart for `importPdfPages`, `importWorkbookTable` or `importWorkbookChart`. In your own program it reads PDF files when you set `PdfSourceReader = ImportOperations.DescribePdf`. The operations for PDF and HTML are in the server by default; when you set `Session`, as above, add `Operations = ImportOperations.Registry` to keep them.

Approvals go to the person at the client, when the client can show a form. Set `Tools.Approval` for clients that cannot; without both, nobody is asked.
