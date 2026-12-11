// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Building;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-017")]
[Requirement("FR-DLS-015")]
public sealed class BuilderLimitTests
{
    private static readonly PageInfo s_page = new(PageKind.Slide, 6, "Slide 7");

    private static DisplayListBuilder NewBuilder(ResourceLimits limits, DiagnosticsReporter? reporter = null)
    {
        return new DisplayListBuilder(BuilderFixtures.Page, s_page, diagnostics: reporter, limits: limits);
    }

    private static Path Line(int points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(Vector2.Zero);
        for (int i = 1; i < points; i++)
        {
            builder.LineTo(new Vector2(i, i));
        }

        return builder.ToPath();
    }

    private static void AssertExceeded(ResourceLimitExceededException exception, LimitId limit, long configured, long observed)
    {
        Assert.AreEqual(limit, exception.LimitId);
        Assert.AreEqual(configured, exception.ConfiguredValue);
        Assert.AreEqual(observed, exception.ObservedValue);
        Assert.AreEqual(6, exception.Location?.PageIndex);
        StringAssert.Contains(exception.Message, limit.Name);
    }

    [TestMethod]
    public void WithoutOptionsTheBuilderUsesTheDefaultsOfTheSpec()
    {
        var limits = new BuilderLimits(null, null, default);

        Assert.AreEqual(1_000_000L, limits.MaxCommands);
        Assert.AreEqual(10_000_000L, limits.MaxPathPoints);
        Assert.AreEqual(100_000L, limits.MaxResourcesPerKind);
        Assert.AreEqual(32, limits.MaxSubListDepth);
    }

    [TestMethod]
    public void TheLimitsAreReadFromTheResourceLimitsOfTheOperation()
    {
        ResourceLimits options = ResourceLimits.Untrusted with { MaxDisplayListCommands = 7, MaxDisplayListPathPoints = 11, MaxDisplayListResourcesPerKind = 13, MaxSubListDepth = 3 };

        var limits = new BuilderLimits(options, null, default);

        Assert.AreEqual(7L, limits.MaxCommands);
        Assert.AreEqual(11L, limits.MaxPathPoints);
        Assert.AreEqual(13L, limits.MaxResourcesPerKind);
        Assert.AreEqual(3, limits.MaxSubListDepth);
        Assert.AreEqual(100_000L, new BuilderLimits(ResourceLimits.Untrusted, null, default).MaxCommands);
        Assert.AreEqual(10_000_000L, new BuilderLimits(ResourceLimits.TrustedDesktop, null, default).MaxCommands);
    }

    [TestMethod]
    public void TheCommandLimitIsReachedExactlyAndTheNextCommandThrowsWithoutRecording()
    {
        DisplayListBuilder builder = NewBuilder(new ResourceLimits { MaxDisplayListCommands = 3 });
        PathId path = builder.AddPath(BuilderFixtures.Triangle);
        PaintId paint = builder.AddPaint(BuilderFixtures.Red);

        builder.FillPath(path, paint);
        builder.FillPath(path, paint);
        builder.FillPath(path, paint);
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => builder.FillPath(path, paint));

        AssertExceeded(exception, LimitIds.MaxDisplayListCommands, 3, 4);
        Assert.AreEqual(3, builder.CommandCount);
        Assert.AreEqual(3, builder.Build().CommandCount);
    }

    [TestMethod]
    public void EveryCommandKindIsCountedAndRejectedAtTheLimit()
    {
        Action<DisplayListBuilder, PathId, PaintId, StrokeId>[] commands =
        [
            static (b, _, _, _) => b.PushTransform(Matrix3x2.Identity),
            static (b, p, _, _) => b.PushClip(p),
            static (b, _, _, _) => b.PushClipGlyphs(new GlyphRunId(0)),
            static (b, _, _, _) => b.PushLayer(LayerParams.Default),
            static (b, _, _, _) => b.BeginTag(new TagId(0)),
            static (b, _, _, _) => b.BeginArtifact(ArtifactKind.Background),
            static (b, _, _, _) => b.BeginElement("slide:256"),
            static (b, p, f, _) => b.FillPath(p, f),
            static (b, p, f, s) => b.StrokePath(p, s, f),
            static (b, _, _, _) => b.DrawImage(new ImageId(0), Matrix3x2.Identity, new RectangleF(0f, 0f, 1f, 1f)),
            static (b, _, f, _) => b.DrawGlyphRun(new GlyphRunId(0), f),
            static (b, _, _, _) => b.DrawList(new SubListId(0)),
            static (b, p, _, _) => b.Link(p, new LinkId(0)),
        ];

        for (int i = 0; i < commands.Length; i++)
        {
            DisplayListBuilder builder = NewBuilder(new ResourceLimits { MaxDisplayListCommands = 1 });
            PathId path = builder.AddPath(BuilderFixtures.Triangle);
            PaintId paint = builder.AddPaint(BuilderFixtures.Red);
            StrokeId stroke = builder.AddStroke(BuilderFixtures.Thin);
            builder.AddGlyphRun(new object());
            builder.AddTag(new object());
            builder.AddImage(new object());
            builder.AddLink(new object());
            DisplayListBuilder sub = builder.BeginSubList();
            sub.FillPath(path, paint);
            builder.DrawList(sub.EndSubList());
            Assert.AreEqual(1, builder.CommandCount);

            Action<DisplayListBuilder, PathId, PaintId, StrokeId> next = commands[i];
            ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => next(builder, path, paint, stroke), $"command kind {i}");

            Assert.AreEqual("MaxDisplayListCommands", exception.LimitId.Name, $"command kind {i}");
            Assert.AreEqual(1, builder.CommandCount, $"command kind {i}");
            Assert.AreEqual(0, builder.ScopeDepth, $"command kind {i}");
        }
    }

    [TestMethod]
    public void TheClosingCommandOfAScopeCountsToo()
    {
        DisplayListBuilder builder = NewBuilder(new ResourceLimits { MaxDisplayListCommands = 1 });

        builder.PushTransform(Matrix3x2.CreateTranslation(1f, 1f));
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(builder.PopTransform);

        AssertExceeded(exception, LimitIds.MaxDisplayListCommands, 1, 2);
        Assert.AreEqual(1, builder.CommandCount);
        Assert.AreEqual(1, builder.ScopeDepth, "The scope stays open, so the page cannot be built as if it were complete.");
        Assert.AreEqual(Matrix3x2.CreateTranslation(1f, 1f), builder.CurrentTransform);
    }

    [TestMethod]
    public void ASubListHasItsOwnCommandBudget()
    {
        DisplayListBuilder page = NewBuilder(new ResourceLimits { MaxDisplayListCommands = 2 });
        PathId path = page.AddPath(BuilderFixtures.Triangle);
        PaintId paint = page.AddPaint(BuilderFixtures.Red);
        page.FillPath(path, paint);

        DisplayListBuilder sub = page.BeginSubList();
        sub.FillPath(path, paint);
        sub.FillPath(path, paint);
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => sub.FillPath(path, paint));
        SubListId id = sub.EndSubList();
        page.DrawList(id);

        AssertExceeded(exception, LimitIds.MaxDisplayListCommands, 2, 3);
        Assert.AreEqual(2, page.CommandCount);
        Assert.AreEqual(2, page.Build().Resources[id].Commands.Length);
    }

    [TestMethod]
    public void TheCommandCountStartsOverWhenThePageIsBuilt()
    {
        DisplayListBuilder builder = NewBuilder(new ResourceLimits { MaxDisplayListCommands = 1 });
        PathId path = builder.AddPath(BuilderFixtures.Triangle);
        PaintId paint = builder.AddPaint(BuilderFixtures.Red);
        builder.FillPath(path, paint);
        builder.Build();

        PathId again = builder.AddPath(BuilderFixtures.Triangle);
        PaintId paintAgain = builder.AddPaint(BuilderFixtures.Red);
        builder.FillPath(again, paintAgain);

        Assert.AreEqual(1, builder.CommandCount);
        Assert.Throws<ResourceLimitExceededException>(() => builder.FillPath(again, paintAgain));
    }

    [TestMethod]
    public void ThePathPointLimitCountsThePointsOfAllStoredPaths()
    {
        DisplayListBuilder builder = NewBuilder(new ResourceLimits { MaxDisplayListPathPoints = 10 });
        Path six = Line(6);
        builder.AddPath(six);
        builder.AddPath(Line(4));

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => builder.AddPath(Line(2)));

        AssertExceeded(exception, LimitIds.MaxDisplayListPathPoints, 10, 12);
        Assert.AreEqual(new PathId(0), builder.AddPath(six), "A path that is stored already costs nothing.");
        Assert.AreEqual(2, builder.Build().Resources.PathCount, "The rejected path was not stored.");
    }

    [TestMethod]
    public void ASinglePathWithMorePointsThanTheLimitIsRejected()
    {
        DisplayListBuilder builder = NewBuilder(new ResourceLimits { MaxDisplayListPathPoints = 5 });

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => builder.AddPath(Line(6)));

        AssertExceeded(exception, LimitIds.MaxDisplayListPathPoints, 5, 6);
        Assert.AreEqual(new PathId(0), builder.AddPath(Line(5)), "A path at the limit is accepted, and the failed call left no trace.");
    }

    [TestMethod]
    public void ThePathPointsOfSubListsCountTowardsThePage()
    {
        DisplayListBuilder page = NewBuilder(new ResourceLimits { MaxDisplayListPathPoints = 8 });
        page.AddPath(Line(5));
        DisplayListBuilder sub = page.BeginSubList();

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => sub.AddPath(Line(4)));

        AssertExceeded(exception, LimitIds.MaxDisplayListPathPoints, 8, 9);
    }

    [TestMethod]
    public void ThePathCountingStartsOverWhenThePageIsBuilt()
    {
        DisplayListBuilder builder = NewBuilder(new ResourceLimits { MaxDisplayListPathPoints = 5 });
        builder.AddPath(Line(5));
        builder.Build();

        Assert.AreEqual(new PathId(0), builder.AddPath(Line(5)));
    }

    [TestMethod]
    public void EveryResourceKindHasItsOwnLimit()
    {
        var limits = new ResourceLimits { MaxDisplayListResourcesPerKind = 2 };
        (string Kind, Func<DisplayListBuilder, int, object> Add)[] kinds =
        [
            ("path", static (b, i) => b.AddPath(Line(i + 2))),
            ("paint", static (b, i) => b.AddPaint(new SolidPaint(new PowerSharp.Primitives.Colors.ColorF(i / 10f, 0f, 0f, 1f)))),
            ("stroke", static (b, i) => b.AddStroke(new StrokeStyle(i + 1f))),
            ("image", static (b, _) => b.AddImage(new object())),
            ("glyph run", static (b, _) => b.AddGlyphRun(new object())),
            ("link", static (b, _) => b.AddLink(new object())),
            ("tag", static (b, _) => b.AddTag(new object())),
            ("sub-list", static (b, _) => b.BeginSubList().EndSubList()),
        ];

        foreach ((string kind, Func<DisplayListBuilder, int, object> add) in kinds)
        {
            DisplayListBuilder builder = NewBuilder(limits);
            add(builder, 0);
            add(builder, 1);

            ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => add(builder, 2), kind);

            AssertExceeded(exception, LimitIds.MaxDisplayListResourcesPerKind, 2, 3);
        }

        // A kind that is full does not stop the others.
        DisplayListBuilder mixed = NewBuilder(limits);
        mixed.AddImage(new object());
        mixed.AddImage(new object());
        Assert.AreEqual(new TagId(0), mixed.AddTag(new object()));
    }

    [TestMethod]
    public void AResourceThatIsStoredAlreadyIsNotAnotherResource()
    {
        DisplayListBuilder builder = NewBuilder(new ResourceLimits { MaxDisplayListResourcesPerKind = 1 });
        Path triangle = BuilderFixtures.Triangle;
        Paint red = BuilderFixtures.Red;
        StrokeStyle thin = BuilderFixtures.Thin;
        builder.AddPath(triangle);
        builder.AddPaint(red);
        builder.AddStroke(thin);

        Assert.AreEqual(new PathId(0), builder.AddPath(triangle));
        Assert.AreEqual(new PaintId(0), builder.AddPaint(red));
        Assert.AreEqual(new StrokeId(0), builder.AddStroke(thin));
    }

    [TestMethod]
    public void TheSubListDepthLimitComesFromTheOptions()
    {
        DisplayListBuilder page = NewBuilder(new ResourceLimits { MaxSubListDepth = 2 });
        DisplayListBuilder first = page.BeginSubList();
        SubListId one = first.EndSubList();
        DisplayListBuilder second = page.BeginSubList();
        second.DrawList(one);
        SubListId two = second.EndSubList();
        DisplayListBuilder third = page.BeginSubList();
        third.DrawList(two);
        SubListId three = third.EndSubList();

        page.DrawList(two);
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => page.DrawList(three));

        AssertExceeded(exception, LimitIds.MaxSubListDepth, 2, 3);
        Assert.AreEqual(1, page.CommandCount);
    }

    [TestMethod]
    public void AnExceededLimitIsReportedToTheReporterBeforeItThrows()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();
        DisplayListBuilder builder = NewBuilder(new ResourceLimits { MaxDisplayListResourcesPerKind = 1 }, reporter);
        builder.AddTag(new object());

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => builder.AddTag(new object()));

        AssertExceeded(exception, LimitIds.MaxDisplayListResourcesPerKind, 1, 2);
        Assert.AreEqual(1, sink.Count);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual("PS0511", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual(6, diagnostic.Location?.PageIndex);
        bool named = false;
        foreach (KeyValuePair<string, string> argument in diagnostic.Arguments)
        {
            named |= argument.Value == "MaxDisplayListResourcesPerKind";
        }

        Assert.IsTrue(named, "The diagnostic names the limit.");
    }

    [TestMethod]
    public void ASubListBuilderSharesTheLimitsAndTheReporterOfThePage()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();
        DisplayListBuilder page = NewBuilder(new ResourceLimits { MaxDisplayListResourcesPerKind = 2, MaxDisplayListCommands = 1 }, reporter);
        page.AddLink(new object());
        DisplayListBuilder sub = page.BeginSubList();
        sub.AddLink(new object());
        PathId path = sub.AddPath(BuilderFixtures.Triangle);
        sub.PushClip(path);

        Assert.Throws<ResourceLimitExceededException>(() => sub.AddLink(new object()));
        Assert.Throws<ResourceLimitExceededException>(sub.PopClip);

        Assert.AreEqual(2, sink.Count);
    }

    [TestMethod]
    public void ADefaultBuilderStillRecordsAFewHundredCommands()
    {
        DisplayListBuilder builder = new(BuilderFixtures.Page);
        PathId path = builder.AddPath(BuilderFixtures.Triangle);
        PaintId paint = builder.AddPaint(BuilderFixtures.Red);

        for (int i = 0; i < 500; i++)
        {
            builder.FillPath(path, paint);
        }

        Assert.AreEqual(500, builder.Build().CommandCount);
    }
}
