// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;
using DrawnPageKind = PowerSharp.Graphics.PageKind;

namespace PowerSharp.Rendering.Tests.Scene.Session;

/// <summary>The render session: captured state, version check, concurrency and disposal (T24.01.01, FR-SCN-001, 002, 005, 007).</summary>
[TestClass]
public sealed class RenderSessionTests
{
    // Nothing is shaped here, so no test needs a font.
    private static readonly FontProvider s_noFonts = FontProvider.Create(new FontOptions { Sources = new FontSources { IncludeSystemFonts = false } });

    [TestMethod]
    public void Create_CapturesVersionOptionsAndDefaultFonts()
    {
        using Presentation presentation = CreateDeck(1);
        var options = new RenderOptions { RenderHiddenShapes = true };
        var builder = new RecordingBuilder();

        using var session = RenderSession.Create(presentation, options, fonts: null, builder);
        _ = session.BuildPage(SlidePage(presentation, 0));

        Assert.AreEqual(presentation.Version, session.PresentationVersion);
        Assert.AreSame(options, session.Options);
        SessionSnapshot snapshot = builder.Requests[0].Snapshot;
        Assert.AreEqual(presentation.Version, snapshot.Version);
        Assert.AreSame(options, snapshot.Options);
        Assert.AreSame(PowerSharpTextDefaults.FontProvider, snapshot.Fonts);
    }

    [TestMethod]
    public void Create_WithoutOptions_UsesTheDefaults()
    {
        using Presentation presentation = CreateDeck(1);
        using RenderSession session = NewSession(presentation);

        Assert.AreEqual(new RenderOptions(), session.Options);
        Assert.AreEqual(OutputColorMode.Color, session.Options.ColorMode);
        Assert.IsFalse(session.Options.IncludeHiddenSlides || session.Options.RenderHiddenShapes || session.Options.RenderEmptyPlaceholders);
        Assert.IsNull(session.Options.Diagnostics);
    }

    [TestMethod]
    public void RenderOptions_UndefinedColorMode_IsRefused()
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RenderOptions { ColorMode = (OutputColorMode)3 });

        Assert.AreEqual("ColorMode", error.ParamName);
    }

    [TestMethod]
    public void Create_DisposedPresentation_Throws()
    {
        Presentation presentation = CreateDeck(1);
        presentation.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => NewSession(presentation));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RenderSession.Create(null!));
    }

    [TestMethod]
    public void BuildPage_AfterAChange_ThrowsNamingBothVersions()
    {
        using Presentation presentation = CreateDeck(1);
        using RenderSession session = NewSession(presentation);
        PageRef page = SlidePage(presentation, 0);
        _ = session.BuildPage(page);
        long captured = presentation.Version;

        presentation.FirstSlideNumber = 7;

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => session.BuildPage(page));
        Assert.AreNotEqual(captured, presentation.Version);
        Assert.Contains(FormattableString.Invariant($"version {captured},"), error.Message);
        Assert.Contains(FormattableString.Invariant($"version {presentation.Version}."), error.Message);
        using RenderSession next = NewSession(presentation);
        _ = next.BuildPage(page);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BuildPage_ChangeDuringTheBuild_Throws(bool buildFails)
    {
        using Presentation presentation = CreateDeck(1);
        var failure = new FormatException();
        var builder = new RecordingBuilder
        {
            During = () =>
            {
                presentation.FirstSlideNumber = 7;
                if (buildFails)
                {
                    throw failure;
                }
            },
        };
        using RenderSession session = NewSession(presentation, builder: builder);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => session.BuildPage(SlidePage(presentation, 0)));

        Assert.AreSame(buildFails ? failure : null, error.InnerException);
    }

    [TestMethod]
    public void BuildPage_FailureWithoutAChange_IsNotHidden()
    {
        using Presentation presentation = CreateDeck(1);
        using RenderSession session = NewSession(presentation, builder: new RecordingBuilder { During = () => throw new FormatException() });

        _ = Assert.ThrowsExactly<FormatException>(() => session.BuildPage(SlidePage(presentation, 0)));
    }

    [TestMethod]
    public void BuildPage_EightThreads_GiveTheResultsOfSequentialBuilds()
    {
        using Presentation expectedDeck = CreateDeck(8);
        string[] expected;
        using (RenderSession sequential = NewSession(expectedDeck, builder: new RecordingBuilder()))
        {
            expected = [.. Enumerable.Range(0, 8).Select(i => Text(sequential.BuildPage(SlidePage(expectedDeck, i))))];
        }

        // A second deck, so that the threads find no effective value resolved.
        using Presentation presentation = CreateDeck(8);
        using RenderSession session = NewSession(presentation, builder: new RecordingBuilder());
        string[] actual = new string[8];
        using var start = new Barrier(8);
        Thread[] threads = [.. Enumerable.Range(0, 8).Select(i => new Thread(() =>
        {
            start.SignalAndWait();
            actual[i] = Text(session.BuildPage(SlidePage(presentation, i)));
        }))];
        Array.ForEach(threads, thread => thread.Start());
        Array.ForEach(threads, thread => thread.Join());

        CollectionAssert.AreEqual(expected, actual);
        Assert.HasCount(8, expected.Distinct());
    }

    [TestMethod]
    public void Dispose_KeepsReturnedPagesAndEndsTheSession()
    {
        using Presentation presentation = CreateDeck(1);
        var builder = new RecordingBuilder();
        RenderSession session = NewSession(presentation, builder: builder);
        PageRef page = SlidePage(presentation, 0);
        ScenePage built = session.BuildPage(page);
        string before = Text(built);
        SessionCaches caches = builder.Requests[0].Caches;
        Assert.AreEqual(1, caches.MathLayouts.Count);

        session.Dispose();
        session.Dispose();

        Assert.AreEqual(0, caches.MathLayouts.Count);
        Assert.AreEqual(before, Text(built));
        Assert.AreEqual(page, built.Page);
        Assert.AreEqual(presentation.Version, session.PresentationVersion);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => session.BuildPage(page));
        _ = presentation.Slides[0].Name;
    }

    [TestMethod]
    public void Dispose_DuringABuild_LetsItFinish()
    {
        using Presentation presentation = CreateDeck(1);
        RenderSession? session = null;
        session = NewSession(presentation, builder: new RecordingBuilder { During = () => session!.Dispose() });

        ScenePage page = session.BuildPage(SlidePage(presentation, 0));

        Assert.IsNotEmpty(Text(page));
    }

    [TestMethod]
    public void BuildPage_EveryPage_LeavesThePresentationAsItWas()
    {
        using Presentation presentation = CreateDeck(3);
        presentation.Slides[1].Hidden = true;
        long version = presentation.Version;
        using RenderSession session = NewSession(presentation);
        var pages = new List<PageRef>();
        pages.AddRange(presentation.Slides.Select((slide, i) => new PageRef(ScenePageKind.Slide, i, ElementRef.Of(slide))));
        pages.AddRange(presentation.Layouts.Select((layout, i) => new PageRef(ScenePageKind.Layout, i, ElementRef.Of(layout))));
        pages.AddRange(presentation.Masters.Select((master, i) => new PageRef(ScenePageKind.Master, i, ElementRef.Of(master))));

        foreach (PageRef page in pages)
        {
            DisplayList list = session.BuildPage(page).DisplayList;
            string label = page.Kind == ScenePageKind.Slide ? (page.Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
            Assert.AreEqual(new PageInfo(DrawnPageKind.Slide, page.Index, label, "en-US", page.Source.ToString()), list.Info);
            Assert.AreEqual(new SizeF(960, 540), list.PageSize);
        }

        Assert.IsGreaterThan(4, pages.Count);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void BuildPage_PageThatDoesNotExist_Throws()
    {
        using Presentation presentation = CreateDeck(1);
        using RenderSession session = NewSession(presentation);
        PageRef slide = SlidePage(presentation, 0);
        PageRef[] wrong =
        [
            default,
            slide with { Kind = ScenePageKind.Layout },
            slide with { Kind = ScenePageKind.ShapeImage },
            slide with { Kind = (ScenePageKind)99 },
            slide with { Index = -1 },
            slide with { SubPage = 1 },
            slide with { Source = ElementRef.Parse("slide:4000") },
            slide with { Source = ElementRef.Deck },
        ];

        foreach (PageRef page in wrong)
        {
            ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => session.BuildPage(page), page.ToString());
            Assert.AreEqual("page", error.ParamName);
        }
    }

    [TestMethod]
    public void BuildPage_Canceled_Throws()
    {
        using Presentation presentation = CreateDeck(1);
        var builder = new RecordingBuilder();
        using RenderSession session = NewSession(presentation, builder: builder);

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => session.BuildPage(SlidePage(presentation, 0), new CancellationToken(canceled: true)));

        Assert.IsEmpty(builder.Requests);
    }

    [TestMethod]
    public void BuildPage_SinkAborts_StopsTheSession()
    {
        using Presentation presentation = CreateDeck(1);
        var sink = new AbortingSink();
        RenderSession? session = null;
        var builder = new RecordingBuilder();
        builder.During = () => builder.Requests[^1].Snapshot.Reporter.Report(DiagnosticDescriptors.InnerPlotAreaIterationDid);
        session = NewSession(presentation, new RenderOptions { Diagnostics = sink }, builder);

        _ = Assert.ThrowsExactly<DiagnosticAbortedException>(() => session.BuildPage(SlidePage(presentation, 0)));
        _ = Assert.ThrowsExactly<DiagnosticAbortedException>(() => session.BuildPage(SlidePage(presentation, 0)));

        Assert.HasCount(1, builder.Requests);
        session.Dispose();
    }

    private static RenderSession NewSession(Presentation presentation, RenderOptions? options = null, ISceneBuilder? builder = null)
    {
        return RenderSession.Create(presentation, options, s_noFonts, builder);
    }

    private static PageRef SlidePage(Presentation presentation, int index)
    {
        return new PageRef(ScenePageKind.Slide, index, ElementRef.Of(presentation.Slides[index]));
    }

    private static string Text(ScenePage page)
    {
        return DisplayListTextWriter.ToText(page.DisplayList);
    }

    private static Presentation CreateDeck(int slides)
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < slides; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
            for (int j = 0; j <= i; j++)
            {
                _ = slide.Shapes.Shapes.AddTextBox(
                    new Rect2D(Length.FromPoints(10 * j), Length.FromPoints(20 * i), Length.FromPoints(100), Length.FromPoints(50)),
                    FormattableString.Invariant($"Slide {i} text {j}"));
            }
        }

        return presentation;
    }

    private sealed class AbortingSink : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            return DiagnosticAction.Abort;
        }
    }

    // Draws a box per shape from its effective frame and font size, so that threads meet in the shared caches of the model.
    private sealed class RecordingBuilder : ISceneBuilder
    {
        private readonly Lock _gate = new();

        public List<PageBuildRequest> Requests { get; } = [];

        public Action? During { get; set; }

        public ScenePage Build(PageBuildRequest request, CancellationToken ct)
        {
            lock (_gate)
            {
                Requests.Add(request);
            }

            During?.Invoke();
            var builder = new DisplayListBuilder(new SizeF(960, 540), new PageInfo(DrawnPageKind.Slide, request.Page.Index, request.Page.Source.ToString()));
            var text = new TextLayoutInputBuilder();
            PaintId black = builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1)));
            foreach (AutoShape shape in request.Source.Shapes.Shapes.OfType<AutoShape>().Where(shape => shape.TextBody is not null))
            {
                Rect2D frame = shape.GetEffectiveFrame().Value.Bounds;
                float size = text.Build(shape.TextBody!, new SizeF(100, 50)).Paragraphs[0].EndStyle.SizePt;
                float x = (float)frame.X.ToPoints();
                float y = (float)frame.Y.ToPoints();
                builder.FillPath(builder.AddPath(new PathBuilder().MoveTo(new(x, y)).LineTo(new(x + size, y)).LineTo(new(x, y + size)).Close().ToPath()), black);
            }

            _ = request.Caches.MathLayouts.GetOrCreate(
                new MathLayoutCacheKey(request.Snapshot, 1, 12, request.Snapshot.Fonts.Version),
                static () => new MathLayoutBox(1, 1, 0));
            return new ScenePage(request.Page, builder.Build(), new SceneMetrics([], default));
        }
    }
}
