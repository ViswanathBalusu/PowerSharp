// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Scene;

/// <summary>
/// Scene construction (T24.28.01, T24.28.03, TR-SCN-018, FR-SCN-511): the input is a presentation package, as for the target <c>pptx-reader</c>. When it loads, the target builds every slide,
/// layout and master, the picture of a shape of each slide, the notes pages of both sources with every placement of the notes and the handouts of every kind, with tags, element markers and an
/// overlay.
/// </summary>
/// <remarks>
/// A load that refuses the package ends the run with an exception that the oracle accepts. After that nothing may throw, not even a <see cref="PowerSharpException"/>: what a reader took has to
/// become a page, with diagnostics for its problems, and what <see cref="SceneInvariants"/> says holds for each page. The target therefore turns such an exception into one that the oracle does not accept. The digest holds the pages, for the determinism check
/// of FR-TST-213; their text is laid out with a font of the fuzzer and those of the document, so that it does not depend on the computer.
/// </remarks>
internal sealed class SceneBuildFuzzTarget : IFuzzTarget
{
    /// <summary>The label of a run that built pages.</summary>
    public const string Built = "built";

    /// <summary>The label of a run whose presentation has no page.</summary>
    public const string Empty = "empty";

    // The placement of the notes belongs to the source that puts the slide and its notes on the page.
    private static readonly PageLayoutOptions[] s_layouts =
    [
        new NotesPageLayout { Source = NotesPageSource.NotesMaster },
        .. Enum.GetValues<NotesPlacement>().Select(static notes => new NotesPageLayout { Source = NotesPageSource.SlideWithNotes, Notes = notes }),
        .. Enum.GetValues<HandoutKind>().Select(static kind => new HandoutPageLayout { Kind = kind }),
    ];

    private static readonly FontOptions s_fonts = new() { Sources = new FontSources { IncludeSystemFonts = false, MemoryFonts = [FontFuzzFonts.Full] } };

    /// <inheritdoc />
    public string Name => "scene-build";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Pptx;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [.. PptxSeedPackages.Templates, .. SceneSeedPackages.Create()];

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } = [.. PptxSeedPackages.Dictionary, .. SceneSeedPackages.Dictionary];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        LoadOptions load = PptxReaderTarget.OptionsOf(scope);
        var reported = new ConcurrentQueue<Diagnostic>();

        // A sink that throws is switched off, so the codes are checked later.
        IDiagnosticsSink sink = DiagnosticsSinks.Callback(diagnostic =>
        {
            reported.Enqueue(diagnostic);
            scope.Diagnostics.Report(diagnostic);
            return DiagnosticAction.Continue;
        });
        using PowerSharp.Presentation presentation = PptxPresentationLoader.Load(stream, DocumentFormat.Pptx, load, cancellationToken: scope.Cancellation);
        var digest = new StringBuilder();
        var overlay = new CrossOverlay();
        int pages;
        try
        {
            pages = Build(presentation, overlay, sink, digest, scope);
            foreach (Diagnostic diagnostic in reported)
            {
                SceneInvariants.CheckCode(diagnostic);
            }
        }
        catch (PowerSharpException exception)
        {
            throw new InvalidOperationException("The presentation loaded, but a page of it could not be built: " + exception.Message, exception);
        }

        return overlay.Calls == pages
            ? new FuzzRunResult(pages, pages == 0 ? Empty : Built, ZipFuzz.HashOf(digest.ToString()))
            : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The overlay drew {overlay.Calls} times over {pages} pages."));
    }

    private static int Build(PowerSharp.Presentation presentation, CrossOverlay overlay, IDiagnosticsSink sink, StringBuilder digest, OperationScope scope)
    {
        ResourceLimits limits = scope.Limits;
        var options = new RenderOptions
        {
            Limits = new SceneLimits(limits.MaxGroupDepth, (int)Math.Min(limits.MaxShapesPerSlide, int.MaxValue), limits.MaxSceneCommandsPerPage, limits.MaxZoomDepth),
            Diagnostics = sink,
            Fonts = s_fonts,
            Time = scope.TimeProvider,
            Structure = StructureMode.Tagged,
            ElementMarkers = ElementMarkerLevel.Shape,
            RenderHiddenShapes = true,
            RenderEmptyPlaceholders = true,
            RenderZoomTargetsLive = true,
            Overlay = overlay,
        };
        using var session = RenderSession.Create(presentation, options);
        TimeSpan budget = limits.MaxDuration ?? OracleOptions.DefaultTimeBudget;
        int pages = 0;
        long started = Stopwatch.GetTimestamp();
        for (int i = 0; i < presentation.Slides.Count; i++)
        {
            Slide slide = presentation.Slides[i];
            Add(session.BuildPage(new PageRef(ScenePageKind.Slide, i, ElementRef.Of(slide)), scope.Cancellation));
            if (slide.Shapes.Descendants().FirstOrDefault() is { } shape)
            {
                Add(session.BuildShapePage(ElementRef.Of(shape), new ShapePageOptions(IncludeBackground: true), scope.Cancellation));
            }
        }

        for (int i = 0; i < presentation.Masters.Count; i++)
        {
            SlideMaster master = presentation.Masters[i];
            Add(session.BuildPage(new PageRef(ScenePageKind.Master, i, ElementRef.Of(master)), scope.Cancellation));
            for (int j = 0; j < master.Layouts.Count; j++)
            {
                Add(session.BuildPage(new PageRef(ScenePageKind.Layout, j, ElementRef.Of(master.Layouts[j])), scope.Cancellation));
            }
        }

        // Hidden slides have a notes page and a place on a handout as well.
        foreach (PageLayoutOptions layout in s_layouts)
        {
            using var printed = RenderSession.Create(presentation, options with { PageLayout = layout });
            foreach (PageRef page in printed.GetPages(PageSelection.AllSlides with { IncludeHidden = true }))
            {
                Add(printed.BuildPage(page, scope.Cancellation));
            }
        }

        return pages;

        void Add(ScenePage page)
        {
            pages++;
            SceneInvariants.CheckTime(Stopwatch.GetElapsedTime(started), budget);
            SceneInvariants.Check(page, options.Limits, presentation);
            _ = digest.Append(page.Page.Kind).Append('|').Append(ZipFuzz.HashOf(DisplayListTextWriter.ToText(page.DisplayList))).Append('\n');
            started = Stopwatch.GetTimestamp();
        }
    }

    // Crosses the page out, as a watermark does.
    private sealed class CrossOverlay : ISceneOverlay
    {
        public int Calls { get; private set; }

        public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
        {
            Calls++;
            SizeF size = builder.PageSize;
            var cross = new PathBuilder()
                .MoveTo(Vector2.Zero).LineTo(new Vector2(size.Width, size.Height))
                .MoveTo(new Vector2(size.Width, 0)).LineTo(new Vector2(0, size.Height))
                .ToPath();
            builder.StrokePath(builder.AddPath(cross), builder.AddStroke(new StrokeStyle(1)), builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 0.5f))));
        }
    }
}
