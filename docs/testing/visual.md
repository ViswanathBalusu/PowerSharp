# Visual harness

How to add a renderer or a suite to the visual regression harness (spec 36 sections 4.7 and 6.4, FR-TST-140 to FR-TST-151). Baselines, thresholds and the approval of a new picture are in [visual-triage.md](visual-triage.md).

## Which test to write

| Question | Test |
|---|---|
| Does a page look as PowerPoint draws it? | A deck of the corpus with PowerPoint's pictures: `RasterVisualSuite` finds it by its tags |
| Did a page change since somebody approved it? | A regression baseline |
| Does a feature change the right pixels? | A deck that the test builds, drawn with and without the feature, as `DisclosureVisualTests` does |
| What does the scene hold? | A display-list snapshot, without pixels |

The tests are in the test project of the assembly that draws, with the category `Visual` (FR-TST-002).

The truth is PowerPoint on Windows. PowerPoint for macOS draws the same slide differently, so its pictures are baselines of their own platform, and a run compares with one platform only (`VisualHarnessOptions.TruthPlatform`). A picture of PowerSharp or of LibreOffice is never a truth baseline.

## Registering a renderer

`IPageRenderer` draws the pages of the corpus files that it knows. `ManagedRasterVisualRenderer` in `tests/PowerSharp.Rendering.Tests/Visual` is the one of the managed raster backend.

| Member | Gives |
|---|---|
| `CanRender`, `Render` | The picture, with straight alpha |
| `GetDisplayList` | The text of `DisplayListTextWriter`. The harness compares it with that of the approved picture before the pixels, so a changed scene shows even when no pixel leaves the tolerance |
| `GetElements` | Where the elements are, back to front. They name what is under a difference |
| `GetMissingFonts` | The fonts that were replaced. A page with one is not compared with PowerPoint |

The last three are optional.

```csharp
var harness = new VisualHarness(BaselineStore.Open(root), [renderer], new VisualHarnessOptions { OutputDirectory = folder });
VisualResults results = harness.Run(pages);
Assert.IsFalse(results.Failed, "...");
```

`Passed` is true only when every page was compared. A page without a reference is inconclusive: neither `Passed` nor `Failed`. Report it with `Assert.Inconclusive` and the reason.

## Adding a deck with pictures of PowerPoint

Give the deck the tag `feature:<name>`, and the ZIP file with `slide<n>.png` (1280 x 720) the tag `feature:<name>-reference`. [corpus.md](corpus.md) describes the manifests. Neither file is committed. `RasterVisualSuite` and `ThumbnailVisualTests` then use the deck without a change of code.

## Decks that the tests make

Some suites make their decks in code (`VisualFixture` in `tests/PowerSharp.Rendering.Tests/Visual`), so that no deck lies in the repository. Each page is compared with a committed picture of our own renderer in the folder `Expected` beside the suite. `POWERSHARP_UPDATE_SNAPSHOTS=1` writes these pictures anew. Look at every picture before you commit it: it shows what the renderer does, not what is right.

`corpus/visual/generated-decks.json` lists the decks and says how to record pictures of PowerPoint for them. As long as `reference` is `null`, the comparison with PowerPoint is inconclusive.

## Reading the results

The output folder has `visual-results.json`, and a folder for each page:

| File | Content |
|---|---|
| `display-list.dl.txt` | What the page draws |
| `display-list.diff` | What changed there since the approved picture |
| `actual.png` | The page of this run |
| `truth-heatmap.png`, `regression-heatmap.png` | How far each pixel is off |
| `truth-side-by-side.png`, `regression-side-by-side.png` | Baseline, page and heatmap |

`RasterVisualSuite` also writes `ssim.md`, a table of the scores with the reasons for the slides that were not compared, and `visual-raster.sarif`. In the nightly run they are in the artifact with the test results.

Read the display-list diff first. No diff and other pixels means that the backend changed; a diff names the command that the scene builder changed.

`tools/visual triage` puts pages with one probable cause together: pages of one file with the same element under their differences, pages that differ in the same places, and pages with the same error.

## Thresholds

The thresholds are those of FR-TST-144 (`Thresholds`). Do not lower one to make a test pass. A kind of page that cannot reach them yet is listed with its measured value and the reason, as in `tests/PowerSharp.Rendering.Tests/Charts/Visual/thresholds.json`.

## SVG in browsers

`SvgVisualTests` in `tests/PowerSharp.Export.Svg.Tests/Visual` draws exported slides in Chromium, Firefox and WebKit at 150 DPI and compares them with the managed rasterizer, for each profile, preset and text mode (RR-SVG-001). The rasterizer is the reference here, not PowerPoint, so the suite uses the comparison and the thresholds of this harness, but no baselines.

`BrowserRenderer` finds the browsers that Playwright installed, in its default folder or in the one of `PLAYWRIGHT_BROWSERS_PATH`, or an installed Chrome, Edge or Firefox. `POWERSHARP_BROWSER` names another program. It does not need the package of Playwright. A test whose engine is missing is inconclusive. WebKit runs on macOS and Linux only.

Both sides draw with the fonts of the test set. The preset `Simple` names the fonts of the viewer, so it is compared with its text as outlines.

The report of every slide is `visual-svg/<test>-<engine>/ssim.md` in the test results, with a picture (rasterizer, browser, heatmap) of each slide below the fifth percentile that the rule asks for.

## PDF and XPS in viewers

`PdfVisualTests` in `tests/PowerSharp.Export.Pdf.Tests/Visual` and `XpsVisualTests` in `tests/PowerSharp.Export.Xps.Tests/Visual` draw exported pages in other viewers and compare them with the managed rasterizer (RR-PDF-001, RR-XPS-001). The rules are those of `ViewerReport`: a median of 0.98 and a fifth percentile of 0.95.

| Viewer | Program | Variable |
|---|---|---|
| Poppler, for PDF | `pdftoppm` | `POWERSHARP_PDFTOPPM` |
| MuPDF, for PDF and both variants of XPS | `mutool` | `POWERSHARP_MUTOOL` |
| PDFium, for PDF | `pdfium_test` | `POWERSHARP_PDFIUM` |

A program is taken from its variable or from `PATH`. Without it the tests of the viewer are inconclusive; nothing is downloaded. The nightly job `export-viewers` has Poppler and MuPDF.

Each viewer draws the decks of the visual corpus (up to 10 slides of each), the conformance scenes of the display list, and a deck with emoji, text that a picture fills, and metafiles. A control draws a wrong page, which has to be found. The reports are `visual-pdf/<test>-<viewer>/ssim.md` and `visual-xps/<test>-<variant>/ssim.md` in the test results, with a picture (rasterizer, viewer, heatmap) of each page below 0.95.

Decks are compared at 150 DPI, and so are the scenes that `SceneViews` does not name. The scenes of that table are small and hold little but edges, hairlines, tiles or enlarged pictures, which each viewer draws in its own way by up to about a pixel. They are compared at 600 or 1200 DPI, where a pixel is less of the scene; pictures get 8 or 16 times the pixels, so that the filter of the viewer reaches less far. A wrong position, color or shape keeps its size in points and stays visible there. The limits are the same for every page, and no scene is left out. The report gives the resolution of each such scene and the reason.

Before you add a scene to the table, look at its picture: every difference has to be of that kind, and must shrink as the resolution grows.

## Pages in browsers

`tests/PowerSharp.Export.Web.Tests/Visual` opens the pages of the HTML and HTML5 exports with the same `BrowserRenderer`:

- `WebVisualTests` compares the slides of every layout with the managed rasterizer (RR-WEB-001).
- `Html5TimingTests` stops the clock of the page and compares the layers with the timeline engine (RR-WEB-002) and the transitions with the composer (RR-WEB-003).
- `WebSecurityTests` opens a deck with the texts and addresses of [corpus/security/web-xss](../../corpus/security/web-xss/README.md) in every format and fails when one of them runs.
- `AccessibilityTests` runs axe-core over the deck of [corpus/accessibility](../../corpus/accessibility/README.md) and goes through the slides with the keyboard. It needs `npm ci --ignore-scripts` in `apps/web`.

The reports and pictures are in `visual-web/<test>-<engine>` in the test results. The nightly job `web-browsers` runs these tests in each engine.

Two checks use a program from outside where it is installed, and are inconclusive elsewhere: the Nu Html Checker (`vnu` on `PATH`, or `POWERSHARP_VNU`) and cmark-gfm (`cmark-gfm` on `PATH`, or `POWERSHARP_CMARK`). The checks of this repository, `HtmlConformance` and `MarkdownStructure`, run everywhere.
