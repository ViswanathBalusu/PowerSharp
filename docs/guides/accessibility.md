# Accessibility

Some people hear a deck instead of seeing it, or cannot tell its colors apart. PowerSharp checks a deck against the success criteria of WCAG 2.2 and the clauses of EN 301 549, and repairs what needs no judgment.

The code of this guide is part of [samples/PowerSharp.Samples.MarkdownToDeck](../../samples/PowerSharp.Samples.MarkdownToDeck/Program.cs).

<!-- snippet-context
using PowerSharp;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Lint;
static Presentation deck = null!;
static string folder = null!;
-->

## Check

```csharp
using var measurement = new LayoutMeasurement();
LintRuleRegistry rules = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build();
AccessibilityReport report = new AccessibilityReporter(rules).Create(deck);
File.WriteAllText(Path.Combine(folder, "accessibility.md"), report.ToMarkdown());
```

Contrast and the other criteria that depend on the place of the text need `PowerSharp.Rendering`. `new AccessibilityReporter()` works without it and says that these criteria need review.

| Status | Meaning |
|---|---|
| `Pass` | Every rule of the criterion ran and found nothing |
| `Fail` | A rule found something. `Findings` has the places and operations that you can send |
| `NotApplicable` | The deck has nothing that the criterion is about |
| `NeedsReview` | A person has to look, and `Reason` says why |

A report without `Fail` does not mean that the deck conforms. A rule sees that a picture has an alternative text, but not whether the text is right.

`ToMarkdown` is for people, `ToJson` for programs and `ToSarif` for the tools that also read the findings of a compiler; [Scanning decks for risks](security-scanning.md) shows SARIF in a build. A model gets the report from the tool `checkAccessibility`.

## Repair

```csharp
ApplyResult repaired = new OperationEngine(OperationRegistry.Core).Apply(
    deck,
    [new FixReadingOrderOperation(), new FixTableHeadersOperation(), new FixAltTextOperation(), new FixContrastOperation { Apply = true }],
    new ApplyOptions { Layout = RenderingLayoutServices.Default });
```

| Operation | What it does | What it leaves to you |
|---|---|---|
| `fixReadingOrder` | Puts the title first and then the shapes from top to bottom, as the eye goes. The slide looks the same | Shapes that would have to pass one that they overlap |
| `fixTableHeaders` | Marks the first row as the header where it looks like one | Tables whose first row may be data |
| `fixAltText` | Marks lines, small plain shapes and backgrounds as decorative | Pictures and shapes that need a description. It never writes one |
| `fixContrast` | Finds the nearest color of the theme with enough contrast. It changes the text only with `apply`, and it needs the layout services of `PowerSharp.Rendering` | Text without such a color |

All of them are part of one batch: undo takes them back together, and a dry run shows the result first. The result of each names what it left alone. Write the missing descriptions with `setAltText`:

```json
{"ops":[{"op":"setAltText","target":"slide:256/shape:4","altText":"Sales grow in every quarter"}]}
```

Say what the picture tells the reader and not that it is a picture. Mark it as decorative when it tells nothing.

## A habit that helps

1. Use the placeholders of the layout. A title in a text box is no title for a screen reader.
2. Give every slide a title of its own.
3. Do not say something with color alone.
4. Check once more after the last change.
