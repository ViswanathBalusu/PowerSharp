// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guides/rendering.md</c> (T24.29.01) and checks what the guide says that it does.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RenderingGuideSnippets
{
    [TestMethod]
    public void TheCodeOfTheGuide_IsTheCodeThatRunsHere()
    {
        GuideDocument.AssertCompiled("rendering.md", "RenderingGuideSnippets.cs");
        GuideDocument.AssertLinks("rendering.md");
    }

    [TestMethod]
    public void EveryDiagnosticOfSceneConstruction_IsInTheGuide()
    {
        string guide = File.ReadAllText(PowerSharp.Tests.Diagnostics.RepositoryFiles.Path("docs/guides/rendering.md"));

        for (int code = 2401; code <= 2414; code++)
        {
            Assert.Contains($"| `PS{code}` |", guide);
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-490")]
    public void Sessions_BuildPages()
    {
        using Presentation presentation = Deck();
        Slide slide = presentation.Slides[0];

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

        Assert.AreEqual(640, image.Width);
        Assert.AreEqual(scene.DisplayList.ContentHash, session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]).DisplayList.ContentHash);
    }

    [TestMethod]
    [Requirement("FR-SCN-491")]
    public void Selections_NameSlides()
    {
        using Presentation presentation = Deck();
        presentation.Slides[1].Hidden = true;
        using var session = RenderSession.Create(presentation);

        IReadOnlyList<PageRef> visible = session.GetPages(PageSelection.AllSlides);
        IReadOnlyList<PageRef> all = session.GetPages(PageSelection.AllSlides with { IncludeHidden = true });
        IReadOnlyList<PageRef> reversed = session.GetPages(PageSelection.Slides(2, 0));
        IReadOnlyList<PageRef> range = session.GetPages(PageSelection.SlideRange(0, 1) with { IncludeHidden = true });

        Assert.AreEqual((2, 3, 2, 2), (visible.Count, all.Count, reversed.Count, range.Count));
    }

    [TestMethod]
    [Requirement("FR-SCN-492")]
    public void Layouts_MakePages()
    {
        using Presentation presentation = Deck();
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        _ = presentation.Slides[0].Comments.Add(author, "Check this number.");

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

        var counts = new List<int>();
        foreach (RenderOptions options in new[] { notes, below, handout, comments })
        {
            int pages = 0;
            foreach (RenderedImage page in presentation.RenderPages(PageSelection.AllSlides, new RasterOptions { Width = 400 }, options))
            {
                using (page)
                {
                    pages++;
                }
            }

            counts.Add(pages);
        }

        Assert.AreEqual("3 3 1 3", string.Join(' ', counts));
        using var session = RenderSession.Create(presentation, comments);
        Assert.AreEqual(presentation.SlideSize.Width.ToPoints() + 200, session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]).DisplayList.PageSize.Width, 0.01);
    }

    [TestMethod]
    [Requirement("FR-SCN-490")]
    public void Options_ChangePages()
    {
        using Presentation presentation = Deck();
        Slide slide = presentation.Slides[0];

        string fontFolder = AppContext.BaseDirectory;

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

        int links = Count(slide.BuildDisplayList(), Opcode.Link);
        int tags = Count(slide.BuildDisplayList(tagged), Opcode.BeginTag);
        int markers = Count(slide.BuildDisplayList(marked), Opcode.BeginElement);

        Assert.AreEqual(1, links);
        Assert.AreEqual(0, Count(slide.BuildDisplayList(unlinked), Opcode.Link));
        Assert.AreEqual(0, Count(slide.BuildDisplayList(), Opcode.BeginTag));
        Assert.IsGreaterThan(0, tags);
        Assert.IsGreaterThan(Count(slide.BuildDisplayList(), Opcode.BeginElement), markers);
        Assert.IsGreaterThan(slide.BuildDisplayList().CommandCount, slide.BuildDisplayList(everything).CommandCount);
        Assert.AreNotEqual(slide.BuildDisplayList().ContentHash, slide.BuildDisplayList(gray).ContentHash);
        Assert.AreNotEqual(slide.BuildDisplayList().ContentHash, slide.BuildDisplayList(flat).ContentHash);
        Assert.AreEqual(slide.BuildDisplayList().ContentHash, slide.BuildDisplayList(clean).ContentHash);
        Assert.AreEqual(slide.BuildDisplayList().ContentHash, slide.BuildDisplayList(scripts).ContentHash);
        Assert.IsGreaterThan(0, slide.BuildDisplayList(fonts).CommandCount);
    }

    // The commands of one kind, those of the lists in the list too.
    private static int Count(DisplayList list, Opcode opcode)
    {
        int count = list.Commands.ToArray().Count(command => command.Opcode == opcode);
        foreach (SubList inner in list.Resources.SubLists.AsSpan())
        {
            count += inner.Commands.ToArray().Count(command => command.Opcode == opcode);
        }

        return count;
    }

    [TestMethod]
    [Requirement("FR-SCN-492")]
    public void ShapesAndThumbnails_AreDrawnAlone()
    {
        using Presentation presentation = Deck();
        Slide slide = presentation.Slides[0];
        Shape shape = slide.Shapes.Shapes.First(static one => one.Name == "Box");

        // Pixels: the outline of the shape, or everything that it draws.
        using RenderedImage outline = shape.RenderToImage();
        using RenderedImage appearance = shape.RenderToImage(new ShapeImageOptions(ShapeImageBounds.Appearance, Raster: new RasterOptions { Dpi = 192 }));

        // Vectors: a page that is as large as the shape.
        ScenePage vector = shape.BuildScene(new ShapePageOptions(ShapeImageBounds.Shape));

        // A small picture of the slide.
        using RenderedImage thumbnail = slide.RenderThumbnail(320);

        Assert.IsGreaterThan(outline.Width * 2, appearance.Width);
        Assert.AreEqual(200, vector.DisplayList.PageSize.Width, 0.01);
        Assert.AreEqual(320, thumbnail.Width);
    }

    [TestMethod]
    [Requirement("FR-SCN-490")]
    public void ContributorsAndOverlays_Draw()
    {
        using Presentation presentation = Deck();
        Slide slide = presentation.Slides[0];
        Table table = slide.Shapes.Shapes.AddTable(2, 2, BuiltInTableStyle.MediumStyle2Accent1);

        var options = new RenderOptions
        {
            Contributors = SceneContributors.Default with { Tables = new PlainFrames() },
            Overlay = new Outlines(),
        };
        ScenePage page = slide.BuildScene(options);

        ElementMetrics box = page.Metrics.Find(ElementRef.Of(slide.Shapes.Shapes.First(static one => one.Name == "Box")))!;
        Console.WriteLine($"{box.Ref}: {box.VisualBounds}");

        Assert.AreEqual(200, box.GeometryBounds.Width, 0.01);
        Assert.IsGreaterThan(200f, box.VisualBounds.Width);
        Assert.AreEqual(page.Metrics.Elements.Count, Count(page.DisplayList, Opcode.StrokePath) - Count(slide.BuildDisplayList(options with { Overlay = null }), Opcode.StrokePath));
        Assert.IsNotNull(table);
    }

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

    [TestMethod]
    [Requirement("FR-SCN-490")]
    public void Diagnostics_TellWhatIsMissing()
    {
        using Presentation presentation = Deck();
        presentation.Slides[0].Shapes.Shapes.First(static one => one.Name == "Box").ClickAction = Hyperlink.ToSlide(presentation.Slides[2]);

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

        // The link leads to a slide that is not among the pages.
        Assert.Contains(static diagnostic => diagnostic.Code.ToString() == "PS2406", sink.Diagnostics);
    }

    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < 3; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
            slide.EnsureNotes().Text = "Notes of the slide.";
        }

        Slide first = presentation.Slides[0];
        AutoShape box = first.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromPoints(100), Length.FromPoints(100), Length.FromPoints(200), Length.FromPoints(100)));
        box.Name = "Box";
        box.EnsureTextBody().SetText("Two words");
        box.ClickAction = Hyperlink.ToUrl("https://example.com/");
        box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(68, 114, 196));
        box.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(255, 192, 0), Length.FromPoints(12)));
        AutoShape arrow = first.Shapes.Shapes.AddAutoShape(PresetShape.Line, new Rect2D(Length.FromPoints(400), Length.FromPoints(100), Length.FromPoints(200), Length.FromPoints(100)));
        arrow.Format.Line = LineProperties.Solid(ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(4)) with { Tail = new LineEnd(LineEndType.Triangle) };
        return presentation;
    }
}
