# Round-trip harness

Loads a file, saves it without an edit and compares both packages (spec 36 sections 4.5, 6.1 and 6.2, FR-TST-090 to FR-TST-098). The code is in `tests/PowerSharp.Conformance/RoundTrip`.

## What it checks

1. The parts, their content types and their relationships are the same. Relationship IDs may differ; the targets may not.
2. XML parts are the same by meaning, other parts byte by byte.
3. A second load and save gives the same bytes as the first.

A difference passes only when a normalization rule accepts it, and the report names that rule. A file that is not in the corpus cache, or a format that is not supported yet, makes the test inconclusive, never passed.

## Registering a subject

A subject is the load and save function of a format:

```csharp
IRoundTripSubject pptx = RoundTripSubject.Create(
    "pptx",
    static input => Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx }),
    static (presentation, output) => presentation.Save(output, DocumentFormat.Pptx));

RoundTripReport report = new RoundTripHarness(pptx, PptxNormalizations.Profile).RunIds([id]);
report.AssertSucceeded();
```

`RunIds` takes manifest IDs, `RunSubset` the name of a file in `corpus/subsets`, and `RunFile` the bytes of a file that a test builds. Make one test case for each file, as `PptxRoundTripTests` does, so that a failure names the file.

## Normalization rules

A rule accepts one kind of difference and says which requirement allows it. The common rules are `NR-36-nn`; a format has its own in `tests/PowerSharp.Conformance/Normalizations/<format>.json`. The rules of PPTX and the reason of each are in [pptx-normalizations.md](pptx-normalizations.md).

Add a rule only when a requirement makes every writer change the file that way. Give it the number after the last one, cite the requirement, and test it with a pair of snippets that it accepts and one that it must not accept. A rule that only makes a test pass hides a loss of data.

## Reading a report

A failing test prints a line for each difference: the rule of the harness (`PSH-RT-nnn`), the part, the path of the element, and the values before and after.

| Rule | Look first at |
|---|---|
| `PSH-RT-001` to `003` | The writer of the package: a lost part, content type or relationship |
| `PSH-RT-004` | The reader and the writer of the element in the path |
| `PSH-RT-005` | A part that should be copied and was written again |
| `PSH-RT-006` | An order or an ID that depends on the run |
| `PSH-RT-008`, `009` | The exception; the file is loaded before anything is compared |

`DiffReportWriter.Write(folder, format, results)` writes the same differences as `differences.html` and `differences.json`. They contain text of the file, so the reports of private files are not published.

## Triage

1. Reproduce with one ID and make the smallest file that shows the difference. Add it as a test that builds the file.
2. Fix the reader or the writer. If a requirement allows the difference, add a rule.
3. If the fix has to wait, add an entry to `corpus/known-issues.json` with the file ID, the harness (`roundtrip-pptx`), the rule or signature, the issue and the milestone at which it expires. The file is then inconclusive, and an expired entry fails the run.
