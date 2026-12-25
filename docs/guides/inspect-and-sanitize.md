# Inspect and sanitize

A deck often holds more than its slides show: notes, comments, names of authors, hidden slides, the file behind a chart. Look at it before it leaves your house, and remove what does not belong there.

The code of this guide is the program [samples/PowerSharp.Samples.Sanitize](../../samples/PowerSharp.Samples.Sanitize/Program.cs).

```bash
dotnet run --project samples/PowerSharp.Samples.Sanitize -c Release
```

<!-- snippet-context
using PowerSharp;
using PowerSharp.Inspection;
using PowerSharp.Privacy;
using PowerSharp.Sanitization;
static Presentation deck = null!;
static InspectionReport report = null!;
-->

## Look

```csharp
InspectionReport report = deck.Inspect();
foreach (InspectionFinding finding in report.Findings)
{
    Console.WriteLine($"{finding.Category}: {finding.Count}, removed by {finding.SanitizeCategory}");
}
```

The report has places, numbers and sizes, and never the content. You can log it, and you can show it to a model.

| Categories | What they are about |
|---|---|
| `Comments`, `SpeakerNotes` | Text for colleagues |
| `HiddenSlides`, `HiddenShapes`, `OffSlideContent`, `CoveredShapes`, `TinyOrTransparentText` | Content that a reader does not see but finds |
| `PersonalDocumentProperties`, `CustomProperties`, `CustomXmlParts`, `SensitivityLabels`, `RevisionAndCreationIds`, `Thumbnails` | What the file says about itself and its authors |
| `EmbeddedObjects`, `ExternalLinks`, `Macros`, `EmbeddedFonts`, `RecordingsAndTimings` | Files, links and programs in the deck |
| `UnusedMasters`, `UnusedLayouts`, `UnusedMedia` | Leftovers, which can hold pictures of an older version |
| `AiContentWithoutDisclosure` | Content that a model has made and no slide says so |
| `OperationLog` | The log of changes, with older texts and the names of those who made them |

`InspectionOptions.Categories` chooses other categories than the default ones, and `InspectionOptions.AllCategories` has all.

## Mask personal data

```csharp
var redaction = new RedactionOptions { Patterns = [new PiiPattern("customerNumber", @"\bC-\d{6}\b")] };
PiiReport found = Redactor.Find(deck, redaction);
PiiReport masked = Redactor.Redact(deck, redaction);
```

`Find` changes nothing, so begin with it. `Redact` puts blocks in the place of mail addresses, telephone numbers, card numbers, IBANs, IP addresses and what your patterns match, in all text of the deck: slides, notes, comments, tables, charts with their workbooks, alternative texts, links and properties. The formatting stays.

- Names and postal addresses are no pattern. No rule finds them for certain; use a pattern for the names that you know, or an `IPiiDetector` of your own.
- The deck is saved to memory and searched once more. `IsVerified` says that this was done, and `IsClean` that nothing was left.
- `NotCovered` lists what was not searched or could not be changed, such as text in pictures, sound and macros. Look at it each time.
- The log of changes goes too, as a whole, because it can hold every older text. The undo history of a running program is never saved, but it still has the old text in memory.

## Remove

```csharp
var options = new SanitizeOptions { Categories = [.. report.Findings.Select(static finding => finding.SanitizeCategory).Distinct()] };
SanitizeResult result = deck.Sanitize(options);
```

Name the categories that you want: nothing else is touched. The sample takes all that the inspection found. That is right for a copy that you send out and wrong for your own file, because it also takes the notes and the hidden slides.

`Removals` says what is gone and how many bytes that freed. `NotRemoved` says what stayed, and why. Some categories are only for sanitizing: `PiiRedaction` masks like `Redactor`, `OleExecutables` and `UnsafeLinks` remove embedded programs and dangerous links, and `AiGenerationRecords` takes the records of what a model made. [Scanning decks for risks](security-scanning.md) finds the risks.

A model uses the tool `inspectDocument` and the operation `sanitizeDocument`. The operation cannot be taken back in a saved file, so ask a person first; [Tools for models](ai-tools.md) shows how.

## In the right order

1. Work on a copy.
2. Inspect, and decide by category.
3. Mask, then remove.
4. Inspect again, and save under a new name. An older file, a backup or a mail still has what you removed.
