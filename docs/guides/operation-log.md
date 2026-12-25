# The operation log

The log records what was done to a deck: each batch of operations, when, by whom, and the version of the deck before and after. Use it to audit what an agent did, or to do the same again.

The code of this guide is the program [samples/PowerSharp.Samples.OperationLog](../../samples/PowerSharp.Samples.OperationLog/Program.cs).

```bash
dotnet run --project samples/PowerSharp.Samples.OperationLog -c Release
```

## Record

The log is off unless you turn it on when the deck is made or loaded. The last argument of `ApplyJson` says who does it.

<!-- snippet-context
using PowerSharp;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
static Presentation deck = null!;
static string lines = null!;
-->

```csharp
using var deck = Presentation.Create(new CreateOptions { EnableOperationLog = true });
var engine = new OperationEngine(OperationRegistry.Core);

string batch = """{ "ops": [ { "op": "addSlide", "layout": { "hint": "title" }, "placeholders": { "title": "Plan", "subtitle": "Draft" } } ] }""";
ApplyResult applied = engine.ApplyJson(deck, batch, null, "planning-agent");
```

Only changes that are made with operations are recorded. A change through the typed API is not in the log.

## Export

The export is JSON Lines: one object on each line.

```csharp
string lines = OperationLogJsonl.ToText(deck.OperationLog);
```

The log is kept in memory and grows with every batch, so write it out. It holds the texts that the operations wrote, also texts that the deck no longer shows. It is not written into the PPTX file unless you set `PptxSaveOptions.EmbedOperationLog`.

## Replay

`Replay` applies a log to a deck that is at the version where the log begins.

```csharp
using var copy = Presentation.Create();
ReplayResult replayed = copy.Replay(OperationLogJsonl.Parse(lines));
```

When the versions do not fit, nothing is applied and the result lists the conflicts with the code `PSA4001`. `ReplayOptions` can allow a rebase. An agent uses the tool `export_operation_log` and the operation `replayOperationLog`.
