# API review: scene construction (T24.20.05)

Scope: the public types of scene construction in `PowerSharp.Rendering` (spec 24 section 3.3) and `PowerSharp.Shapes.BlackWhiteMode`, checked on 2026-12-23 against API1 to API12 ([spec 01](../../spec/01-architecture.md) section 12), IR-ARC-003, IR-ARC-004 and FR-SCN-494 ([spec 24](../../spec/24-scene-construction.md)). The baseline is `src/PowerSharp.Rendering/PublicAPI.Unshipped.txt`, and `src/PowerSharp/PublicAPI.Unshipped.txt` for `BlackWhiteMode`. This is the review of the author; the owner of the API still has to approve it. The types of charts, tables, text, images, vision and raster output in the namespaces below `PowerSharp.Rendering` are not part of it.

| Rule | Result |
|---|---|
| Baseline (API10, IR-ARC-004) | Met for 35 of the 36 types of the sketch; `InkRenderOptions` does not exist yet (T24.07.05). An undeclared or a missing member (RS0016, RS0017) is an error of the build. |
| API1 | Met. |
| API2 | Met. Every list and dictionary is non-null. `null` has one meaning in each place, which the documentation names: no metrics of text, no outline, no override, the default. |
| API3 | Met. Every class and record is `sealed` or static, except `PageLayoutOptions`: it is abstract with a constructor that only the library can call, so its three layouts are all there are. `PageRef`, the only small value, is a `readonly record struct`. |
| API4 | Met. `RenderSession.GetPages` and `SceneMetrics.Elements` are `IReadOnlyList`, `SceneOverrides.Elements` is an `IReadOnlyDictionary`. The results have no mutation methods, because they are not edited. `BuildPages` and `RenderPages` are `IEnumerable`, so that pages are built while they are read. |
| API5 | Met for lengths that a caller sets: `CommentsAreaOptions.Width` is a `Length` and `HandoutPageLayout.PageSize` a `Size2D`. Results are in points of the page, see point 1. Opacities and shares are fractions from 0 to 1. |
| API6 | Met, except for `RenderSession.GetPages`, see point 2. The calls that build pages take a `CancellationToken`, and `BuildPages` reports to `RenderOptions.Progress`. |
| API7 | Does not apply: the scene types read and write no files. `IVideoFrameSource` gives a `ReadOnlyMemory<byte>`. |
| API8 | Options are records with init-only properties that check their values. The entry points that draw pixels take two of them, see point 3. |
| API9 | Met. The build fails on a public member without documentation (CS1591), and all 45 types of the scope have a summary for the type and for each member. |
| API11 | Open, see point 4. |
| API12 | Met. No type of `System.Drawing` is in the baseline. |
| FR-SCN-494, namespace | Met. All types of the sketch are in `PowerSharp.Rendering`, whatever folder their file is in, and the entry points are extension methods of `RenderingExtensions`. `BlackWhiteMode` belongs to the model and is in `PowerSharp.Shapes` of the core assembly. |
| Backend neutrality | Met. No member of `RenderOptions` belongs to one output format. |

## Names of the page kinds

Three enumerations tell the kind of a page:

| Type | Tells |
|---|---|
| `PowerSharp.PageKind` | which part of the document model a page is |
| `PowerSharp.Graphics.PageKind` | what a display list draws; its numbers are in the stored encodings |
| `PowerSharp.Rendering.ScenePageKind` | what a session is asked to build |

`ScenePageKind` keeps its longer name. Code that renders imports `PowerSharp` and often `PowerSharp.Graphics` too, where `PageKind` alone is ambiguous already, and a third type of that name would make it worse. The values differ as well: only a session knows a handout page and an image of one shape besides layouts and masters. Section 3.3 of the spec states how the kinds map to those of a display list.

## Differences from the sketch

1. Not there yet: `RenderOptions.Ink` with `InkRenderOptions` (T24.07.05) and `RenderOptions.DisableText3D` (T24.12.07).
2. The entry points of `RenderingExtensions` take a `CancellationToken` as the last parameter, as API6 asks.
3. `HandoutPageLayout.PageSize` is a `Size2D`; there is no type `Size`.
4. Additional members: `RenderSession.ImageMaterializer`, `RenderOptions.Fields`, `AnimationState`, `ChartLimits`, `ShowPlaceholderPrompts` and `SmartArtTagging`, and `RenderingExtensions.UseVisualExtents`.
5. Types that the sketch names without a declaration: `SceneContext`, `IInlineMathRenderer`, `IInkRenderer`, `IModel3DRenderer`, `ElementKind`, `NotesPageSource`, `StructureMode` and `ReadingOrderMode`. Additional types: `SubElementMetrics`, `FieldRendering` and `SmartArtTagging`.

## Points to decide

Points 1 to 4 deviate from API5, API6, API8 and API11. The [review guide](../review-guide.md) asks for a change of the spec and a decision entry for each one that is kept.

1. `ElementMetrics`, `TextMetrics`, `SubElementMetrics` and `SceneContext` give places and sizes as `float` points, `RectangleF` and `Matrix3x2`, not as `Length`. They describe the display list, which has the same unit. Default: keep them.
2. `RenderSession.GetPages` takes no token, although it lays out long notes and comments to count their pages. `BuildPages` and the exporters cancel that work through an internal method. Default: add `CancellationToken ct = default` before 1.0.
3. `RenderToImage` and `RenderPages` take `RasterOptions` and `RenderOptions`, and the shape forms of `BuildScene` and `BuildDisplayList` take `ShapePageOptions` and `RenderOptions`; API8 allows one. `TiffOptions.Render` shows the other way, one record inside the other. Default: keep the sketch, because the first record is about the output and the second about the content, and state the exception in API8.
4. `ISceneOverlay`, `SceneContext`, the renderer interfaces of `SceneContributors` and `RenderSession.ImageMaterializer` are for those who extend the renderer, but do not carry `EditorBrowsable(Advanced)`. Default: add it before 1.0 to all of them but `ISceneOverlay`.
5. `SceneOverrides` keeps the dictionary of the caller and does not copy it. A caller that changes it while pages are built changes the result. Default: say so in the documentation (T24.29.04), or copy it.
