# Visual regression harness and triage

How rendered pages are compared with pictures, and how a maintainer approves a new picture (spec 36 sections 4.7 and 6.4, FR-TST-140 to FR-TST-151). How to write a renderer or a suite is in [visual.md](visual.md).

## Parts

| Part | Where |
|---|---|
| Image, PNG, SSIM, pixel metrics, heatmap, side-by-side picture | `tests/PowerSharp.TestUtilities/Imaging` (namespace `PowerSharp.Testing.Imaging`) |
| Baselines, thresholds, harness | `tests/PowerSharp.TestUtilities/Visual` (namespace `PowerSharp.Testing.Visual`) |
| Manifests of the baselines | `corpus/baselines/<group>.json`, schema `corpus/baselines/manifest.schema.json` |
| Pictures | the corpus store and `corpus/.cache`, by SHA-256, never in git |
| Triage and approval | `tools/visual` |

A test that only needs to compare two images uses `ImageComparer.Compare(expected, actual, mask)` or `Ssim.Compute`. Do not write another SSIM.

## Baselines

A page has up to two baselines, and a run reports both comparisons:

- **Truth**: the render of PowerPoint. The thresholds apply to the whole subset: the median SSIM is at least 0.95 (`Thresholds.Milestone2`), and for version 1.0 at least 0.97 with a fifth percentile of at least 0.92 (`Thresholds.Release`). Only the reference tool ([tools/reference-render](../../tools/reference-render/README.md)) writes these baselines. Each names the platform of PowerPoint, and a run compares with one platform only, Windows by default. When pages have no such picture, the results and the triage say "truth skipped" with the number of pages and the reason, and the regression baselines decide (FR-TST-175).
- **Regression**: an approved render of PowerSharp. Every page must have an SSIM of at least 0.999 and at most 0.1% of its pixels more than 2/255 off.

A regression baseline also has the display list of the approved page, when the renderer gives one. A changed display list is reported (`PSH-VI-005`) and does not fail a page alone; the pixels decide.

A page without a baseline, or whose reference has fonts that are not here, is inconclusive: the run does not pass, and the message says why.

A mask leaves a rectangle out, for example a field with the current date. It needs a reason.

## Running the harness

A test project implements `IPageRenderer` for its pages and passes it to the harness:

```csharp
var harness = new VisualHarness(BaselineStore.Open(root), [renderer], new VisualHarnessOptions { OutputDirectory = folder });
VisualResults results = harness.Run(pages);
```

The output folder gets `visual-results.json` and, for each failing page, the actual image, the heatmap and the side-by-side picture (baseline, actual, heatmap). In the heatmap black is equal, dark blue up to 2/255, yellow up to 16, red above 16 and white above 64.

## Triage

```bash
dotnet run --project tools/visual -c Release -- triage --results <folder>
```

lists the failing pages, the worst first, with the paths of their pictures and of the changes of their display lists; the pages that were not compared; and the pages without an approved picture. Pages with one probable cause are one item: they have the same element under their differences, differ in the same places or fail with the same message. For each page either open an issue, and the page stays failing, or approve the new picture:

```bash
dotnet run --project tools/visual -c Release -- approve --results <folder> --page team/shapes#slide-3 --approver "<name>" --reason "<what changed>" --justification FR-TXT-042
```

The justification names a requirement, a task, a decision or an issue (`#123`). The command stores the picture in `corpus/.cache` and in the store (`--store`, or `POWERSHARP_CORPUS_STORE` when it is a folder) and changes only `corpus/baselines/<group>.json`. Open a pull request with that change alone. CI runs `dotnet run --project tools/visual -c Release -- validate` and rejects an approval without a justification and any approval of a truth baseline.
