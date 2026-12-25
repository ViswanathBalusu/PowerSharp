# Rendering

`PowerSharp.Rendering` turns slides into pages. A page (`ScenePage`) has a display list, which is the drawing commands in points, and the metrics of what is on it. Every export and every picture is made from such pages, so the options here apply to all of them. The size, pixel format and file format of pictures are in [Raster output](raster-output.md).

In the examples `presentation` is a loaded deck and `slide` is one of its slides.

<!-- snippet-context
using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
static Presentation presentation = null!;
static Slide slide = null!;
static Shape shape = null!;
static RenderSession session = null!;
static RenderOptions options = null!;
static string fontFolder = null!;
static int pages;
-->

## Pages and sessions

`BuildScene` and `RenderToImage` are for one page. For several pages create a `RenderSession`: it reads the fonts, themes and pictures once. A session belongs to one version of the presentation, which must not change while pages are built. Dispose the session afterwards.

```csharp
// One page, and one picture.
ScenePage scene = slide.BuildScene();
using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = 640 });

// Many pages.
using var session = RenderSession.Create(presentation);
foreach (PageRef page in session.GetPages(PageSelection.AllSlides))
{
    ScenePage built = session.BuildPage(page);
    Console.WriteLine($"page {page.Index}: {built.DisplayList.CommandCount} commands, {built.Metrics.Elements.Count} elements");
}
```

`BuildPages` builds pages ahead on several threads and gives them in order. `MaxDegreeOfParallelism` limits the threads and `Progress` is told about every page.

## Page selection

Positions count from 0. Hidden slides are left out unless the selection or `RenderOptions.IncludeHiddenSlides` includes them. The order of the positions is the order of the pages.

```csharp
IReadOnlyList<PageRef> visible = session.GetPages(PageSelection.AllSlides);
IReadOnlyList<PageRef> all = session.GetPages(PageSelection.AllSlides with { IncludeHidden = true });
IReadOnlyList<PageRef> reversed = session.GetPages(PageSelection.Slides(2, 0));
IReadOnlyList<PageRef> range = session.GetPages(PageSelection.SlideRange(0, 1) with { IncludeHidden = true });
```

## Page layouts

`RenderOptions.PageLayout` tells what a page shows.

| Layout | Pages |
|---|---|
| `SlidePageLayout` | one for each slide (the default), with an area for comments if you want |
| `NotesPageLayout` | a slide with its notes: the notes page of the deck, or the slide with the notes below it |
| `HandoutPageLayout` | one to nine slides on a page, with an optional page of comments |

```csharp
// The notes page of PowerPoint. Long notes continue on further pages.
var notes = new RenderOptions { PageLayout = new NotesPageLayout() };

// The slide itself with its notes below it.
var below = new RenderOptions { PageLayout = new NotesPageLayout { Source = NotesPageSource.SlideWithNotes, Notes = NotesPlacement.BelowTruncated } };

// Six slides on a page, with numbers.
var handout = new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.SixHorizontal, PrintSlideNumbers = true } };

// Slides with their comments in an area at the right.
var comments = new RenderOptions
{
    PageLayout = new SlidePageLayout
    {
        Comments = CommentsPlacement.Right,
        CommentsArea = new CommentsAreaOptions(Width: Length.FromPoints(200), IncludeReplies: false),
    },
};
```

Pass the options to `RenderPages`, `SaveAsImages` or an export.

```csharp
foreach (RenderedImage page in presentation.RenderPages(PageSelection.AllSlides, new RasterOptions { Width = 400 }, options))
{
    using (page)
    {
        pages++;
    }
}
```

## Options

```csharp
// Only the fonts of a folder and of the deck: the same result on every computer.
var fonts = new RenderOptions { Fonts = new FontOptions { Sources = new FontSources { IncludeSystemFonts = false, Folders = [fontFolder] }, DefaultRegularFont = "Example Sans" } };

// Hidden slides, hidden shapes and the prompts of empty placeholders.
var everything = new RenderOptions { IncludeHiddenSlides = true, RenderHiddenShapes = true, RenderEmptyPlaceholders = true };

// Colors as PowerPoint prints them in grayscale or in black and white.
var gray = new RenderOptions { ColorMode = OutputColorMode.Grayscale };

// No ink.
var clean = new RenderOptions { Ink = new InkRenderOptions(HideInk: true) };

// No link regions, or scripts kept.
var unlinked = new RenderOptions { EmitLinks = false };
var scripts = new RenderOptions { AllowScriptLinks = true };

// Headings, paragraphs, figures and artifacts, for tagged PDF and accessible HTML.
var tagged = new RenderOptions { Structure = StructureMode.Tagged, ReadingOrder = ReadingOrderMode.TitleFirst, TitleHeadingLevel = 2 };

// Markers around every word, which name the text they come from.
var marked = new RenderOptions { ElementMarkers = ElementMarkerLevel.Word };

// Text with 3D formatting drawn flat, and lines that run on under their arrowheads.
var flat = new RenderOptions { DisableText3D = true, DisableLineEndCropping = true };
```

- Links and markers draw nothing. An export makes hyperlinks of the links and finds the parts of a page with the markers.
- `javascript:` links are dropped unless `AllowScriptLinks` is set. Links that run programs or macros are always dropped.
- `ColorMode` follows the black-and-white setting of each shape. To convert the pixels of a finished picture use the pixel formats of [Raster output](raster-output.md).
- `Fields` and `Time` decide what date and slide number fields show. Set `Time` for pictures that do not depend on the day.
- `Resources` reads linked pictures. Without it nothing outside of the file is read.

## Shapes and thumbnails

```csharp
// Pixels: the outline of the shape, or everything that it draws.
using RenderedImage outline = shape.RenderToImage();
using RenderedImage appearance = shape.RenderToImage(new ShapeImageOptions(ShapeImageBounds.Appearance, Raster: new RasterOptions { Dpi = 192 }));

// Vectors: a page that is as large as the shape.
ScenePage vector = shape.BuildScene(new ShapePageOptions(ShapeImageBounds.Shape));

// A small picture of the slide.
using RenderedImage thumbnail = slide.RenderThumbnail(320);
```

| `ShapeImageBounds` | The image shows |
|---|---|
| `Slide` | the whole slide with the shape at its place |
| `Shape` | the bounds of the outline after the rotation; a line can reach beyond them |
| `Appearance` | the shape with its line, arrowheads and effects |
| `Frame` | the position and size in the file after the rotation; the rest is cut off |

## Contributors and overlays

A contributor draws tables, charts, SmartArt, equations, ink or 3D models instead of the library. It draws in the coordinates of the frame. An overlay draws over the finished page and gets its metrics.

```csharp
// Draws a gray box where a table is.
private sealed class PlainFrames : IGraphicFrameRenderer
{
    public bool CanRender(GraphicFrame frame)
    {
        return true;
    }

    public void Render(GraphicFrame frame, SceneContext context, DisplayListBuilder builder)
    {
        PaintId gray = builder.AddPaint(new SolidPaint(new ColorF(0.8f, 0.8f, 0.8f, 1)));
        builder.FillPath(builder.AddPath(Box(new RectangleF(0, 0, context.FrameSize.Width, context.FrameSize.Height))), gray);
    }
}

// Outlines every element of a page.
private sealed class Outlines : ISceneOverlay
{
    public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
    {
        PaintId red = builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 1)));
        StrokeId thin = builder.AddStroke(new StrokeStyle(1));
        foreach (ElementMetrics element in metrics.Elements)
        {
            builder.StrokePath(builder.AddPath(Box(element.VisualBounds)), thin, red);
        }
    }
}

private static PowerSharp.Graphics.Paths.Path Box(RectangleF box)
{
    return new PathBuilder()
        .MoveTo(new(box.Left, box.Top)).LineTo(new(box.Right, box.Top)).LineTo(new(box.Right, box.Bottom)).LineTo(new(box.Left, box.Bottom)).Close()
        .ToPath();
}
```

```csharp
var options = new RenderOptions
{
    Contributors = SceneContributors.Default with { Tables = new PlainFrames() },
    Overlay = new Outlines(),
};
ScenePage page = slide.BuildScene(options);

ElementMetrics box = page.Metrics.Find(ElementRef.Of(slide.Shapes.Shapes.First(static one => one.Name == "Box")))!;
Console.WriteLine($"{box.Ref}: {box.VisualBounds}");
```

`GeometryBounds` are the bounds of the outline and `VisualBounds` include lines and effects. A contributor or overlay that throws does not end the rendering: its drawing is replaced by the fallback and `PS2405` is reported.

`SceneContributors.Islands` makes pixels of shapes that a perspective camera sees. Exports and pictures set it themselves. A page from `BuildScene` or from your own session has such shapes as vectors in the nearest parallel view, unless you set it.

## Diagnostics

Rendering does not fail because of a part that it cannot draw. It reports the part to `RenderOptions.Diagnostics`.

```csharp
var sink = new CollectingDiagnosticsSink();
using var session = RenderSession.Create(presentation, new RenderOptions { Diagnostics = sink });
foreach (ScenePage page in session.BuildPages(PageSelection.Slides(0)))
{
    Console.WriteLine(page.Page);
}

foreach (Diagnostic diagnostic in sink.Diagnostics)
{
    Console.WriteLine($"{diagnostic.Severity} {diagnostic.Code}: {diagnostic.Message} ({diagnostic.ElementRef})");
}
```

| Code | Severity | Meaning |
|---|---|---|
| `PS2401` | warning | the layout or master of a slide is missing; the slide is drawn without what it inherits |
| `PS2402` | info | a graphic frame has unknown content and no fallback; nothing is drawn |
| `PS2403` | info | 3D formatting is approximated; reported once for each page |
| `PS2404` | info | an effect graph has parts that a list of effects cannot hold; its first supported effects are drawn |
| `PS2405` | warning | a contributor is missing or failed; the fallback is drawn |
| `PS2406` | info | a link leads to a slide that is not among the pages; it is dropped |
| `PS2407` | info | an unsafe or unsupported link is dropped |
| `PS2408` | warning | slides that zooms draw inside slides are nested too deeply or in a circle; the rest is cut off |
| `PS2409` | warning | a limit of `RenderOptions.Limits` is reached; the rest of the page is dropped |
| `PS2410` | warning | the page size of the file is invalid; it is replaced or limited |
| `PS2411` | info | notes do not fit on a page and are cut off |
| `PS2412` | info | text has an unknown warp; it is drawn straight |
| `PS2413` | info | ink is not drawn |
| `PS2414` | warning | an element could not be drawn because of an internal error; it is skipped |

See the [code catalog](../reference/codes.md).
