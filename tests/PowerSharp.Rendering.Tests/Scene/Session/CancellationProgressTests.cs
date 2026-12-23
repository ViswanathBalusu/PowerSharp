// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Progress;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Session;

/// <summary>How a build stops, and what it reports (FR-SCN-473, FR-SCN-474, T24.19.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CancellationProgressTests
{
    private const int ManyShapes = 2_000;

    [TestMethod]
    [Requirement("FR-SCN-473")]
    [Timeout(60_000)]
    public void CancelingAfter10Milliseconds_StopsAPageOf2000ShapesWithin50()
    {
        // The build itself cancels, in the first element after 10 ms, so no other thread has to get a processor in time. Another program can still take the
        // processor away between the cancellation and the exception, which only makes an attempt longer: the fastest one shows the work that is left.
        const int Attempts = 10;
        CancellationTokenSource? source = null;
        long started = 0;
        long canceled = 0;
        SceneBuilder builder = WithFill(_ =>
        {
            if (canceled == 0 && Stopwatch.GetElapsedTime(started).TotalMilliseconds >= 10)
            {
                canceled = Stopwatch.GetTimestamp();
                source!.Cancel();
            }
        });
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = builder, Fonts = TestFonts.Provider };
        AddShapes(scene.Presentation.Slides[0].Shapes.Shapes);
        TimeSpan best = TimeSpan.MaxValue;
        for (int i = 0; i < Attempts && best.TotalMilliseconds > 50; i++)
        {
            using var attempt = new CancellationTokenSource();
            source = attempt;
            using RenderSession session = scene.NewSession();
            PageRef page = session.GetPages(PageSelection.AllSlides)[0];
            canceled = 0;
            started = Stopwatch.GetTimestamp();

            _ = Assert.ThrowsExactly<OperationCanceledException>(() => session.BuildPage(page, attempt.Token));

            TimeSpan taken = Stopwatch.GetElapsedTime(canceled);
            best = taken < best ? taken : best;
        }

        Assert.IsLessThanOrEqualTo(50, best.TotalMilliseconds);
    }

    [TestMethod]
    [Requirement("FR-SCN-473")]
    [DataRow(0)]
    [DataRow(7)]
    [DataRow(19)]
    public void NoElementIsBegun_AfterTheCancellation(int last)
    {
        using var source = new CancellationTokenSource();
        int begun = 0;
        SceneBuilder builder = WithFill(_ =>
        {
            if (begun++ == last)
            {
                source.Cancel();
            }
        });
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = builder };
        for (int i = 0; i < 20; i++)
        {
            _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", x: i);
        }

        using RenderSession session = scene.NewSession();
        PageRef page = session.GetPages(PageSelection.AllSlides)[0];

        OperationCanceledException exception = Assert.ThrowsExactly<OperationCanceledException>(() => session.BuildPage(page, source.Token));

        Assert.AreEqual(source.Token, exception.CancellationToken);
        Assert.AreEqual(last + 1, begun);
        scene.Sink.AssertNone("PS2414");
    }

    // A group is measured with all its children before the first of them is drawn.
    [TestMethod]
    [Requirement("FR-SCN-473")]
    public void MeasuringALargeGroup_StopsAtTheNextChild()
    {
        using var source = new CancellationTokenSource();
        int asked = 0;
        var filter = new TestFilter(() =>
        {
            if (++asked == 100)
            {
                source.Cancel();
            }
        });
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = new SceneBuilder(SceneComponents.Default with { Filter = filter }) };
        var group = new GroupShape();
        scene.Presentation.Slides[0].Shapes.Shapes.Add(group);
        for (int i = 0; i < 500; i++)
        {
            _ = TestSceneEnvironment.AddBox(group.Shapes, "box", x: i);
        }

        using RenderSession session = scene.NewSession();
        PageRef page = session.GetPages(PageSelection.AllSlides)[0];

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => session.BuildPage(page, source.Token));

        Assert.AreEqual(100, asked);
    }

    [TestMethod]
    [Requirement("FR-SCN-473")]
    public void TextLayout_GetsTheToken()
    {
        using var source = new CancellationTokenSource();
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = WithFill(_ => source.Cancel()), Fonts = TestFonts.Provider };
        AddText(TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "text"), "some text");
        using RenderSession session = scene.NewSession();
        PageRef page = session.GetPages(PageSelection.AllSlides)[0];

        // The fill and the text belong to one element, so it is the layout that stops.
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => session.BuildPage(page, source.Token));

        Assert.AreEqual(0, session.Caches.TextLayouts.Count);
        Assert.AreEqual(0, session.Caches.Work.GlyphRunEmissions);
    }

    [TestMethod]
    [Requirement("FR-SCN-473")]
    public void Contributors_GetTheToken()
    {
        using var source = new CancellationTokenSource();
        var renderer = new CancelingRenderer(source);
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = FrameScene.Add(scene.Presentation.Slides[0], FrameScene.Chart());
        using RenderSession session = scene.NewSession(new RenderOptions { Contributors = SceneContributors.Default with { Charts = renderer } });
        PageRef page = session.GetPages(PageSelection.AllSlides)[0];

        // The cancellation is no failure of the renderer, for which a fallback would be drawn.
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => session.BuildPage(page, source.Token));

        Assert.AreEqual(source.Token, renderer.Token);
        scene.Sink.AssertNone("PS2405");
    }

    [TestMethod]
    [Requirement("FR-SCN-474")]
    [DataRow(1)]
    [DataRow(4)]
    public void EveryPage_IsReportedOnceInOrder_BeforeItIsYielded(int degree)
    {
        const int Slides = 9;
        var progress = new RecordingProgress();
        using var scene = new TestSceneEnvironment(Slides);
        scene.Presentation.Slides[2].Hidden = true;
        using RenderSession session = scene.NewSession(new RenderOptions { MaxDegreeOfParallelism = degree, Progress = progress });
        int[] slides = [0, 1, 3, 4, 5, 6, 7, 8];

        int yielded = 0;
        foreach (ScenePage page in session.BuildPages(PageSelection.AllSlides))
        {
            Assert.HasCount(++yielded, progress.Reports);
            Assert.AreEqual(page.Page.Index, progress.Reports[^1].SlideIndex);
        }

        CollectionAssert.AreEqual(
            slides.Select((slide, i) => new ProgressInfo(ProgressPhase.Rendering, (i + 1) / 8.0, i + 1, 8, ProgressUnit.Pages, SlideIndex: slide)).ToList(),
            progress.Reports);
    }

    [TestMethod]
    [Requirement("FR-SCN-474")]
    public void HandoutPages_HaveNoSlide()
    {
        var progress = new RecordingProgress();
        using var scene = new TestSceneEnvironment(slides: 3);
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.Two }, Progress = progress });

        Assert.AreEqual(2, session.BuildPages(PageSelection.AllSlides).Count());

        CollectionAssert.AreEqual(new int?[] { null, null }, progress.Reports.Select(static report => report.SlideIndex).ToArray());
        CollectionAssert.AreEqual(new long[] { 1, 2 }, progress.Reports.Select(static report => report.Completed).ToArray());
    }

    [TestMethod]
    [Requirement("FR-SCN-473")]
    [Requirement("FR-SCN-474")]
    [DataRow(1)]
    [DataRow(4)]
    public void AfterTheCancellation_NothingIsReported(int degree)
    {
        using var source = new CancellationTokenSource();
        var progress = new RecordingProgress(report =>
        {
            if (report.Completed == 3)
            {
                source.Cancel();
            }
        });
        using var scene = new TestSceneEnvironment(slides: 12);
        using RenderSession session = scene.NewSession(new RenderOptions { MaxDegreeOfParallelism = degree, Progress = progress });

        int yielded = 0;
        _ = Assert.Throws<OperationCanceledException>(() =>
        {
            foreach (ScenePage _ in session.BuildPages(PageSelection.AllSlides, source.Token))
            {
                yielded++;
            }
        });

        Assert.AreEqual(3, yielded);
        Assert.HasCount(3, progress.Reports);
    }

    [TestMethod]
    [Requirement("FR-SCN-474")]
    [DataRow(1)]
    [DataRow(4)]
    public void AnExceptionOfTheHandler_EndsTheBuild(int degree)
    {
        var progress = new RecordingProgress(static _ => throw new InvalidOperationException("enough"));
        using var scene = new TestSceneEnvironment(slides: 6);
        using RenderSession session = scene.NewSession(new RenderOptions { MaxDegreeOfParallelism = degree, Progress = progress });

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => session.BuildPages(PageSelection.AllSlides).Count());

        Assert.AreEqual("enough", exception.Message);
        Assert.HasCount(1, progress.Reports);
    }

    private static SceneBuilder WithFill(Action<ElementContext> before)
    {
        IElementPart fill = SceneComponents.Default.Fill!;
        return new SceneBuilder(SceneComponents.Default with
        {
            Fill = new TestPart(element =>
            {
                before(element);
                fill.Emit(element);
            }),
        });
    }

    private static void AddShapes(ShapeCollection shapes)
    {
        for (int i = 0; i < ManyShapes; i++)
        {
            AddText(TestSceneEnvironment.AddBox(shapes, "box", x: i % 50 * 14, y: i / 50 * 12, width: 90, height: 20), FormattableString.Invariant($"text {i}"));
        }
    }

    private static void AddText(AutoShape shape, string text)
    {
        shape.EnsureTextBody().Paragraphs[0].AppendRun(text, new RunProperties { Latin = new TextFont(TestFonts.DefaultRegularFamily) });
    }

    private sealed class RecordingProgress(Action<ProgressInfo>? handler = null) : IProgress<ProgressInfo>
    {
        // Without a lock: the reports come from the thread that takes the pages.
        public List<ProgressInfo> Reports { get; } = [];

        public void Report(ProgressInfo value)
        {
            Reports.Add(value);
            handler?.Invoke(value);
        }
    }

    private sealed class CancelingRenderer(CancellationTokenSource source) : IGraphicFrameRenderer
    {
        public CancellationToken Token { get; private set; }

        public bool CanRender(GraphicFrame frame)
        {
            return true;
        }

        public void Render(GraphicFrame frame, SceneContext context, DisplayListBuilder builder)
        {
            Token = context.CancellationToken;
            source.Cancel();
            context.CancellationToken.ThrowIfCancellationRequested();
        }
    }

    private sealed class TestFilter(Action asked) : IShapeFilter
    {
        public bool IsDrawn(Shape shape, PageBuildState page)
        {
            if (shape is not GroupShape)
            {
                asked();
            }

            return true;
        }
    }
}
