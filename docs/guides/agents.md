# Working on a deck as an agent

An agent does not edit a presentation object by object. It reads a compact view, sends a batch of operations, checks the result and takes a step back when it was wrong. The complete program of this guide is [samples/Agents/AgentLoop/Program.cs](../../samples/Agents/AgentLoop/Program.cs); the samples job builds and runs it and compares its output with [AgentLoop.expected.txt](../../samples/Agents/AgentLoop/AgentLoop.expected.txt).

```bash
dotnet run --project samples/Agents/AgentLoop -c Release
```

<!-- snippet-context
using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering.Vision;
static Presentation deck = null!;
static Slide slide = null!;
-->

## Set up

Turn the history on to be able to undo, and create one engine over the operation registry.

```csharp
using var deck = Presentation.Create(new CreateOptions { EnableHistory = true });
var engine = new OperationEngine(OperationRegistry.Core);
```

## Describe

`Describe` returns a `DeckView`: the slides, shapes and texts with the refs that operations target, such as `slide:257/shape:2`, and the version of the deck. `ToJson()` gives the form that goes into a prompt.

```csharp
DeckView view = deck.Describe();
```

## Apply with guards

A request is a JSON object with an `ops` array. It is atomic by default: either every operation is applied or none.

```json
{ "ifMatchVersion": 1, "ops": [ { "op": "setText", "target": "slide:257/shape:2", "text": "Quarterly results", "expectText": "" } ] }
```

Two guards protect against working from stale knowledge:

- `ifMatchVersion` rejects the whole request when the deck changed since it was described. Describe again and repeat.
- `expectText` on a text operation rejects it when that element does not hold the text the agent read.

`ApplyResult.Status` says what happened. Each entry of `Errors` has a stable `Code`, a message and a hint that says how to repair the request; warnings are listed there too.

## Lint

Add `"lint": true` to a request to get `ApplyResult.Lint` with the findings of the changed deck, such as text that does not fit or low contrast. With `"dryRun": true` nothing changes, so the agent can ask what a request would do.

## Render for vision

`RenderForVision` (package `PowerSharp.Rendering`) draws a slide at a size that suits a vision model. With `Marks` it numbers the shapes, and `VisionImage.Marks` maps each number back to a ref.

```csharp
VisionImage image = slide.RenderForVision(new VisionRenderOptions { Marks = true, MaxLongEdge = 640 });
```

## Undo

Each applied request is one step of the history.

```csharp
deck.History!.Undo();
```
