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
