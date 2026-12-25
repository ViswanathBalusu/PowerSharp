# Scanning decks for risks

`ScanSecurity` looks for what makes a deck dangerous to open or to pass on: macros that start by themselves, embedded programs, ActiveX controls, links to other files and servers, links that show another address than they open, fonts that may not be embedded, and parts that are damaged or far too large. It reads the file only. No code of the deck runs, no object is activated and no address is opened.

The code of this guide is part of [samples/PowerSharp.Samples.Provenance](../../samples/PowerSharp.Samples.Provenance/Program.cs).

<!-- snippet-context
using PowerSharp;
using PowerSharp.Reporting;
using PowerSharp.Reporting.Sarif;
using PowerSharp.SecurityScanning;
static Presentation deck = null!;
static SecurityScanReport report = null!;
static Stream sarif = null!;
-->

## Scan

```csharp
SecurityScanReport report = deck.ScanSecurity();
```

| Member | Content |
|---|---|
| `Findings` | What was found, each with `RuleId`, `Severity`, `Message`, the elements and the parts |
| `SanitizeCategory` of a finding | The category of `Sanitize` that removes the risk, or nothing when none does |
| `Gaps` | What could not be checked, and why |
| `IsTruncated` | Whether there were more findings than `ScanOptions.MaxFindings` |

A scan without findings means that none of these patterns is there. It does not mean that a deck is safe, and it does not replace a virus scanner. Treat a report with `Gaps` as one with a finding.

A model can use the same scan with the tool `scanSecurity`.

## Decide

| Deck | What to do |
|---|---|
| From somebody you know, with macros that you expect | Read the findings of the macros; they name the risky calls |
| From a stranger | Remove everything that has a category with `Sanitize`, and save under a new name |
| One that you send out | Look at external links and hidden content; [the limits](../reference/limits.md) and the inspection report help |

## In a build

SARIF is the format that code scanners write. Editors and code hosts such as GitHub and Azure DevOps read it.

```csharp
report.ToFindings().WriteSarif(sarif, new SarifOptions { Presentation = deck, SourcePath = "decks/plan.pptx" });
```

- `SourcePath` tells which deck it was. An absolute path is written as an address, of a relative one only the name.
- A finding points to a part inside the deck, such as `ppt/slides/slide1.xml`, when `Presentation` was loaded from a file. There is no line of source code, so a code host lists the finding with its text and cannot show it in a file.
- The output is the same for the same findings, whatever the time or the machine, so it can be compared between two builds.

Write one file for each deck. With GitHub Actions, give each its own category:

```yaml
- name: Scan the deck
  run: dotnet run --project tools/ScanDeck -c Release -- decks/plan.pptx artifacts/plan.sarif
- name: Show the findings
  if: always()
  uses: github/codeql-action/upload-sarif@v4
  with:
    sarif_file: artifacts/plan.sarif
    category: deck-plan
```

`tools/ScanDeck` stands for your own program, a few lines around the two calls above. Let it end with an error when a finding has a severity that you do not accept. The findings are uploaded anyway because of `if: always()`.
