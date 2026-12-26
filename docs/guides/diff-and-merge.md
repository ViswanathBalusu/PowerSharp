# Compare and merge decks

`Presentation.Diff` finds what changed between two versions of a deck, and `Presentation.Merge` brings the changes of two people together. Neither changes the decks that it gets. The types are in the namespace `PowerSharp.Diffing`; the images of the visual diff need the package `PowerSharp.Rendering`. The code below is that of the sample `samples/PowerSharp.Samples.DeckDiff`, which runs in the tests.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Diffing;
using PowerSharp.Rendering.Vision;
static Presentation before = null!;
static Presentation after = null!;
static DeckDiff diff = null!;
static Presentation plan = null!;
static Presentation ours = null!;
static Presentation theirs = null!;
static Stream output = null!;
static int number;
-->

## Diff

```csharp
DeckDiff diff = Presentation.Diff(before, after);
foreach (DiffChange change in diff.Changes)
{
    Console.WriteLine($"{change.Kind} {change.ElementKind} {change.AfterRef ?? change.BeforeRef} {change.PropertyPath}");
}
```

A change says that a slide, shape or other element was added, removed, moved or changed. A changed one has the path of the property and the values before and after. Texts are compared word by word, so a text with two changed words gives two changes. `diff.IsEmpty` is true for two decks that are the same.

A chart is compared by its data. The paths are `chart/type`, `chart/title`, `chart/legend`, `chart/axis:value/max` and the like, `chart/categories`, `chart/series:2` for a series that was added or removed, `chart/series:1/name`, and `chart/series:1/point:4` for one value. When more than 16 values of a series changed, or their number, there is one change `chart/series:1/values` with all of them. Series are paired by their names, so a series that only moved has no changed values. Colors, fonts and number formats are left out when `IncludeFormatting` is off.

### How slides and shapes are paired

- Slides and shapes with the same ID are the same, wherever they are now. This is the usual case: both decks come from one file.
- The rest is paired by its content: text, kind and place. `DiffOptions.SimilarityThreshold` says how similar two of them have to be, from 0 to 1; the default is 0.8. Pairs that are less similar count as one removed and one added.
- On a slide with very many shapes only the IDs count, so that a hostile file cannot use up the time. `DiffOptions.Limits` has the numbers, and `DiffOptions.Diagnostics` is told.

### What is compared

| Option | Default | Meaning |
|---|---|---|
| `Scopes` | everything | Which parts of the deck are compared. |
| `IncludeFormatting` | `true` | Fills, lines, fonts and the like. Turn it off to see content only. |
| `CaseSensitive`, `WhitespaceSensitive` | `true` | How texts are compared. |

## Outputs

| Method | Gives |
|---|---|
| `ToMarkdown()` | A summary for people, slide by slide. |
| `ToJson()` | The document of the schema `deck-diff`; `DeckDiff.FromJson` reads it. |
| `ToJsonPatch(beforeView, afterView)` | An RFC 6902 patch from the `DeckView` of the first deck to that of the second. |
| `DiffDecksTool.Run(before, after, "sarif")` | A SARIF log with one note for each change, for code review systems. |

```csharp
File.WriteAllText("changes.md", diff.ToMarkdown());
```

## Visual diff

`RenderVisualDiff` gives an image of each changed slide, before on the left and after on the right, with the changed places highlighted and numbered, and a legend below.

```csharp
foreach (VisionImage image in diff.RenderVisualDiff(before, after))
{
    File.WriteAllBytes($"slide-{++number}.png", image.Data.ToArray());
}
```

## Merge

`Merge` takes the version that both people began with, and theirs. What only one of them changed is taken from that one.

```csharp
using MergeResult result = Presentation.Merge(plan, ours, theirs, new MergeOptions { Policy = MergePolicy.Fail });
if (result.Merged is { } merged)
{
    merged.Save(output, DocumentFormat.Pptx);
}
else
{
    foreach (MergeConflict conflict in result.Conflicts)
    {
        Console.WriteLine($"{conflict.OursRef}: {conflict.Property}: {conflict.OursValue} or {conflict.TheirsValue}");
    }
}
```

A conflict is something that both changed in different ways. The policy says what happens then:

| Policy | Result |
|---|---|
| `Fail` (default) | There is no merged deck, and the result lists every conflict (`PSA4011`). |
| `PreferOurs`, `PreferTheirs` | The value of that side is taken. |
| `KeepBoth` | Ours stays, and a copy of their shape or slide is added after it, with " (theirs)" at the end of its name. An element that one side deleted and the other edited stays. |

With a policy other than `Fail` the conflicts are listed too, with what was done in `Resolution`. `Remapped` has the refs of elements that got another ID in the merged deck. `ToJson()` writes the document of the schema `merge-report`.

## For agents and on the command line

An agent host offers the same over the handles of open decks: the tool `diffDecks` (`DiffDecksTool.RunByHandles`), whose report is that of `ToJson()`, and the operation `mergeDecks` (`MergeDecksOperation.Run`), which returns the handle of a new deck and changes no open one.

```json
{ "before": "deck-1", "after": "deck-2", "format": "json" }
```

```json
{ "op": "mergeDecks", "base": "deck-1", "ours": "deck-2", "theirs": "deck-3", "policy": "preferOurs" }
```

```shell
powersharp diff before.pptx after.pptx --markdown --visual changes
```

The exit code of `powersharp diff` is 1 when the decks differ.
