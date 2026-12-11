// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Tests.Building;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Paints;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-037")]
public sealed class PaintSpaceTests
{
    // The second row of the linear part is zero: every point maps onto a line, so the matrix has no inverse.
    private static readonly Matrix3x2 s_singular = new(1f, 0f, 0f, 0f, 5f, 7f);

    private static readonly GradientStops s_stops = GradientStops.Create(
        [new GradientStop(0f, new ColorF(0f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(1f, 1f, 1f, 1f))]);

    private static readonly PageInfo s_fifthSlide = new(PageKind.Slide, 4, "Slide 5", sourceElementRef: "slide:260");

    private static LinearGradientPaint Linear(Matrix3x2? transform = null)
    {
        return new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), s_stops, transform: transform);
    }

    private static RadialGradientPaint Radial(Matrix3x2? transform = null)
    {
        return new RadialGradientPaint(new PointF(0f, 0f), 0f, new PointF(0f, 0f), 10f, s_stops, transform: transform);
    }

    // One paint of each kind, all with the same transform.
    private static IEnumerable<Paint> OfEveryKind(Matrix3x2 transform)
    {
        var box = new RectangleF(0f, 0f, 4f, 4f);
        yield return Linear(transform);
        yield return Radial(transform);
        yield return new SweepGradientPaint(new PointF(1f, 1f), 0f, 3f, s_stops, transform: transform);
        yield return new RectGradientPaint(box, box, s_stops, transform: transform);
        yield return new ShapeGradientPaint(new PathId(0), box, s_stops, transform: transform);
        yield return PatternPaint.FromSubList(new SubListId(0), box, transform);
        yield return PatternPaint.FromImage(new ImageId(0), box, transform);
        yield return new ImagePaint(new ImageId(0), ImageTileMode.Tile, transform: transform);
    }

    private static (DisplayListBuilder Builder, CollectingDiagnosticsSink Sink, DiagnosticsReporter Reporter) NewRecording(DiagnosticsOptions? options = null)
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = ((options ?? DiagnosticsOptions.Default) with { Sink = sink }).CreateReporter();
        var builder = new DisplayListBuilder(BuilderFixtures.Page, s_fifthSlide, diagnostics: reporter);
        builder.AddPath(BuilderFixtures.Triangle);
        builder.AddStroke(BuilderFixtures.Thin);
        builder.AddGlyphRun(new object());
        return (builder, sink, reporter);
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        foreach (KeyValuePair<string, string> argument in diagnostic.Arguments)
        {
            if (argument.Key == name)
            {
                return argument.Value;
            }
        }

        throw new AssertFailedException("The diagnostic has no argument '" + name + "'.");
    }

    [TestMethod]
    public void ComposeAppliesThePaintTransformBeforeTheCurrentTransform()
    {
        var move = Matrix3x2.CreateTranslation(10f, 0f);
        var scale = Matrix3x2.CreateScale(2f);

        // A point of the paint moves by 10 into the space of the command, which the current transform then doubles.
        var paintThenCurrent = Vector2.Transform(Vector2.Zero, PaintSpace.Compose(move, scale));
        var currentThenPaint = Vector2.Transform(Vector2.Zero, PaintSpace.Compose(scale, move));

        Assert.AreEqual(new Vector2(20f, 0f), paintThenCurrent);
        Assert.AreEqual(new Vector2(10f, 0f), currentThenPaint);
    }

    [TestMethod]
    public void ComposeIsTheProductInTheRowVectorConvention()
    {
        var paintTransform = new Matrix3x2(1f, 2f, 3f, 4f, 5f, 6f);
        var current = new Matrix3x2(7f, 8f, 9f, 10f, 11f, 12f);

        Matrix3x2 composed = PaintSpace.Compose(paintTransform, current);

        // Row vector p x A x B: M31 = 5 * 7 + 6 * 9 + 11, M32 = 5 * 8 + 6 * 10 + 12.
        Assert.AreEqual(new Matrix3x2(25f, 28f, 57f, 64f, 100f, 112f), composed);
        Assert.AreEqual(Matrix3x2.Multiply(paintTransform, current), composed);
    }

    [TestMethod]
    public void ComposeWithTheIdentityLeavesTheOtherMatrixAlone()
    {
        var m = new Matrix3x2(0.5f, -1.25f, 3f, 0.75f, 12f, -3f);

        Assert.AreEqual(m, PaintSpace.Compose(m, Matrix3x2.Identity));
        Assert.AreEqual(m, PaintSpace.Compose(Matrix3x2.Identity, m));
    }

    [TestMethod]
    public void TransformOfReturnsTheTransformOfEveryPaintKind()
    {
        Matrix3x2 transform = Matrix3x2.CreateScale(2f, 3f) * Matrix3x2.CreateTranslation(4f, 5f);

        int count = 0;
        foreach (Paint paint in OfEveryKind(transform))
        {
            Assert.AreEqual(transform, PaintSpace.TransformOf(paint), paint.Kind.ToString());
            count++;
        }

        Assert.AreEqual(8, count);
        Assert.AreEqual(Matrix3x2.Identity, PaintSpace.TransformOf(Linear()));
    }

    [TestMethod]
    public void ASolidPaintHasTheIdentityTransform()
    {
        Assert.AreEqual(Matrix3x2.Identity, PaintSpace.TransformOf(BuilderFixtures.Red));
    }

    [TestMethod]
    public void NullPaintIsRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PaintSpace.TransformOf(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PaintSpace.TryCompute(null!, Matrix3x2.Identity, out _));
    }

    [TestMethod]
    public void TryComputeReturnsTheProductForAnInvertiblePaintSpace()
    {
        var move = Matrix3x2.CreateTranslation(10f, 0f);
        var scale = Matrix3x2.CreateScale(2f);

        foreach (Paint paint in OfEveryKind(move))
        {
            Assert.IsTrue(PaintSpace.TryCompute(paint, scale, out Matrix3x2 space), paint.Kind.ToString());
            Assert.AreEqual(PaintSpace.Compose(move, scale), space);
        }
    }

    [TestMethod]
    public void TryComputeRejectsASingularPaintTransformForEveryKind()
    {
        foreach (Paint paint in OfEveryKind(s_singular))
        {
            Assert.IsFalse(PaintSpace.TryCompute(paint, Matrix3x2.Identity, out _), paint.Kind.ToString());
        }
    }

    [TestMethod]
    public void TryComputeRejectsASingularCurrentTransform()
    {
        Assert.IsFalse(PaintSpace.TryCompute(Linear(), s_singular, out Matrix3x2 space));
        Assert.AreEqual(s_singular, space);
    }

    [TestMethod]
    public void TryComputeRejectsAProductThatIsNearlySingular()
    {
        // Each factor is invertible, but the determinant of the product is 1e-20, below the singularity threshold of Affine.TryInvert.
        var tiny = Matrix3x2.CreateScale(1e-5f);

        Assert.IsTrue(Affine.TryInvert(tiny, out _));
        Assert.IsFalse(PaintSpace.TryCompute(Linear(tiny), tiny, out _));
    }

    [TestMethod]
    public void TryComputeRejectsAProductThatOverflows()
    {
        var huge = Matrix3x2.CreateScale(1e30f);

        Assert.IsFalse(PaintSpace.TryCompute(Linear(huge), huge, out Matrix3x2 space));
        Assert.IsFalse(float.IsFinite(space.M11));
    }

    [TestMethod]
    public void ASolidPaintIsUsableEvenUnderASingularTransform()
    {
        Assert.IsTrue(PaintSpace.TryCompute(BuilderFixtures.Red, s_singular, out Matrix3x2 space));
        Assert.AreEqual(s_singular, space);
    }

    [TestMethod]
    public void TryComputeAgreesWithTheEvaluatorOnWhatIsSingular()
    {
        // The evaluator draws nothing for a paint transform that Affine.TryInvert rejects; the builder drops on the same rule.
        Matrix3x2[] transforms = [Matrix3x2.Identity, s_singular, Matrix3x2.CreateScale(1e-8f), Matrix3x2.CreateScale(2f, 0f)];
        foreach (Matrix3x2 transform in transforms)
        {
            bool builderKeeps = PaintSpace.TryCompute(Linear(transform), Matrix3x2.Identity, out _);

            Assert.AreEqual(Affine.TryInvert(transform, out _), builderKeeps);
        }
    }

    [TestMethod]
    public void AFillWithASingularPaintTransformIsDroppedAndReported()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, _) = NewRecording();
        PathId path = new(0);
        PaintId paint = builder.AddPaint(Linear(s_singular));

        builder.FillPath(path, paint);

        Assert.AreEqual(0, builder.CommandCount);
        Assert.AreEqual(1, sink.Count);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual("PS0304", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(4, diagnostic.Location?.PageIndex);
        Assert.AreEqual("LinearGradient", Argument(diagnostic, "paintKind"));
        Assert.AreEqual("FillPath", Argument(diagnostic, "command"));
        Assert.AreEqual("4", Argument(diagnostic, "pageIndex"));
        Assert.AreEqual("slide:260", diagnostic.ElementRef);
        Assert.AreEqual(0, builder.Build().CommandCount);
    }

    [TestMethod]
    public void AStrokeWithASingularPaintTransformIsDroppedAndReported()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, _) = NewRecording();
        PaintId paint = builder.AddPaint(Radial(s_singular));

        builder.StrokePath(new PathId(0), new StrokeId(0), paint);

        Assert.AreEqual(0, builder.CommandCount);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("RadialGradient", Argument(sink.Diagnostics[0], "paintKind"));
        Assert.AreEqual("StrokePath", Argument(sink.Diagnostics[0], "command"));
    }

    [TestMethod]
    public void EveryPaintKindWithASingularTransformDropsTheFill()
    {
        foreach (Paint paint in OfEveryKind(s_singular))
        {
            (DisplayListBuilder builder, CollectingDiagnosticsSink sink, _) = NewRecording();
            builder.AddImage(new object());
            PaintId id = AddPaintChecked(builder, paint);

            builder.FillPath(new PathId(0), id);

            Assert.AreEqual(0, builder.CommandCount, paint.Kind.ToString());
            Assert.AreEqual(1, sink.Count, paint.Kind.ToString());
            Assert.AreEqual(paint.Kind.ToString(), Argument(sink.Diagnostics[0], "paintKind"));
        }
    }

    // A pattern paint refers to a sub-list that must exist; the other kinds only to the path and image added by NewRecording.
    private static PaintId AddPaintChecked(DisplayListBuilder builder, Paint paint)
    {
        if (paint is PatternPaint { TileSubList: { } })
        {
            SubListId tile = builder.BeginSubList().EndSubList();
            return builder.AddPaint(PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 4f, 4f), s_singular));
        }

        return builder.AddPaint(paint);
    }

    [TestMethod]
    public void AnInvertiblePaintTransformKeepsTheCommandAndReportsNothing()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, _) = NewRecording();
        PaintId paint = builder.AddPaint(Linear(Matrix3x2.CreateScale(2f)));

        builder.FillPath(new PathId(0), paint);
        builder.StrokePath(new PathId(0), new StrokeId(0), paint);

        Assert.AreEqual(2, builder.CommandCount);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void ASingularCurrentTransformDropsAGradientButNotASolidFill()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, _) = NewRecording();
        PaintId gradient = builder.AddPaint(Linear());
        PaintId solid = builder.AddPaint(BuilderFixtures.Red);

        builder.PushTransform(s_singular);
        builder.FillPath(new PathId(0), gradient);
        builder.FillPath(new PathId(0), solid);
        builder.PopTransform();

        // PushTransform, the solid fill and PopTransform; the gradient fill is gone.
        Assert.AreEqual(3, builder.CommandCount);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0304", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    public void ThePaintSpaceIncludesTheCurrentTransformOfTheOpenScopes()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, _) = NewRecording();
        PaintId paint = builder.AddPaint(Linear(Matrix3x2.CreateScale(1e-5f)));

        builder.FillPath(new PathId(0), paint);
        Assert.AreEqual(1, builder.CommandCount);

        // 1e-5 times 1e-5 is not invertible, though each factor is.
        builder.PushTransform(Matrix3x2.CreateScale(1e-5f));
        builder.FillPath(new PathId(0), paint);

        Assert.AreEqual(2, builder.CommandCount);
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    public void ARestoredTransformMakesTheSamePaintUsableAgain()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, _) = NewRecording();
        PaintId paint = builder.AddPaint(Linear());

        using (builder.Transform(s_singular))
        {
            builder.FillPath(new PathId(0), paint);
        }

        builder.FillPath(new PathId(0), paint);

        Assert.AreEqual(3, builder.CommandCount);
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    public void AGlyphRunIsDroppedWhenEitherPaintIsUnusable()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, DiagnosticsReporter reporter) = NewRecording();
        PaintId good = builder.AddPaint(Linear());
        PaintId badLinear = builder.AddPaint(Linear(s_singular));
        PaintId badRadial = builder.AddPaint(Radial(s_singular));
        var run = new GlyphRunId(0);
        var stroke = new StrokeId(0);

        builder.DrawGlyphRun(run, good, stroke, good);
        Assert.AreEqual(1, builder.CommandCount);
        Assert.AreEqual(0, sink.Count);

        builder.DrawGlyphRun(run, badLinear, stroke, good);
        builder.DrawGlyphRun(run, good, stroke, badRadial);
        Assert.AreEqual(1, builder.CommandCount);
        Assert.AreEqual(2, sink.Count);
        Assert.AreEqual("DrawGlyphRun", Argument(sink.Diagnostics[0], "command"));

        // Both paints are unusable: the command is dropped once and each paint is reported.
        builder.DrawGlyphRun(run, badLinear, stroke, badRadial);
        Assert.AreEqual(1, builder.CommandCount);
        Assert.AreEqual(2, sink.Count);
        Assert.AreEqual(4, reporter.Complete().Entries[0].Count);
    }

    [TestMethod]
    public void AGlyphRunWithASingularFillAndNoStrokeIsDropped()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, _) = NewRecording();
        PaintId bad = builder.AddPaint(Linear(s_singular));

        builder.DrawGlyphRun(new GlyphRunId(0), bad);

        Assert.AreEqual(0, builder.CommandCount);
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    public void AnArgumentErrorOfAGlyphRunWinsOverTheDrop()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, _) = NewRecording();
        PaintId bad = builder.AddPaint(Linear(s_singular));

        Assert.ThrowsExactly<ArgumentException>(() => builder.DrawGlyphRun(new GlyphRunId(0), bad, new StrokeId(0), null));

        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void RepeatedDropsOfTheSameKindAreDeliveredOnceAndCounted()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, DiagnosticsReporter reporter) = NewRecording();
        PaintId linear = builder.AddPaint(Linear(s_singular));
        PaintId radial = builder.AddPaint(Radial(s_singular));

        builder.FillPath(new PathId(0), linear);
        builder.FillPath(new PathId(0), linear);
        builder.FillPath(new PathId(0), linear);
        builder.FillPath(new PathId(0), radial);
        builder.StrokePath(new PathId(0), new StrokeId(0), linear);

        // One per page, paint kind and command; the summary still counts every dropped command.
        Assert.AreEqual(3, sink.Count);
        DiagnosticSummary summary = reporter.Complete();
        Assert.AreEqual(1, summary.Entries.Count);
        Assert.AreEqual(5, summary.Entries[0].Count);
        Assert.AreEqual(0, summary.Dropped);
    }

    [TestMethod]
    public void WithoutAReporterTheCommandIsStillDropped()
    {
        var builder = new DisplayListBuilder(BuilderFixtures.Page);
        PathId path = builder.AddPath(BuilderFixtures.Triangle);
        PaintId paint = builder.AddPaint(Linear(s_singular));

        builder.FillPath(path, paint);

        Assert.IsNull(builder.Diagnostics);
        Assert.AreEqual(0, builder.CommandCount);
    }

    [TestMethod]
    public void AReporterThatDeliversOnlyErrorsStillDropsTheCommand()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, _) = NewRecording(DiagnosticsOptions.Default with { MinimumSeverity = DiagnosticSeverity.Error });
        PaintId paint = builder.AddPaint(Linear(s_singular));

        builder.FillPath(new PathId(0), paint);

        Assert.AreEqual(0, builder.CommandCount);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void ASuppressedCodeIsNotDeliveredButTheCommandIsDropped()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, DiagnosticsReporter reporter) = NewRecording(
            DiagnosticsOptions.Default with { Suppressed = new HashSet<DiagnosticCode> { DiagnosticCode.Parse("PS0304") } });
        PaintId paint = builder.AddPaint(Linear(s_singular));

        builder.FillPath(new PathId(0), paint);

        Assert.AreEqual(0, builder.CommandCount);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void AStrictReporterAbortsAtTheDroppedCommand()
    {
        (DisplayListBuilder builder, CollectingDiagnosticsSink sink, DiagnosticsReporter reporter) = NewRecording(DiagnosticsOptions.Strict);
        PaintId paint = builder.AddPaint(Linear(s_singular));

        DiagnosticAbortedException exception = Assert.ThrowsExactly<DiagnosticAbortedException>(() => builder.FillPath(new PathId(0), paint));

        Assert.AreEqual("PS0304", exception.Diagnostic.Code.Value);
        Assert.AreEqual(0, builder.CommandCount);
        Assert.IsTrue(reporter.IsAborted);
        Assert.AreEqual("PS0304", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    public void ACommandInASubListIsCheckedAndReportedWithThePageIndex()
    {
        (DisplayListBuilder page, CollectingDiagnosticsSink sink, _) = NewRecording();
        PaintId bad = page.AddPaint(Linear(s_singular));
        PaintId good = page.AddPaint(Linear());

        DisplayListBuilder sub = page.BeginSubList();
        Assert.AreSame(page.Diagnostics, sub.Diagnostics);
        sub.FillPath(new PathId(0), bad);
        sub.FillPath(new PathId(0), good);
        SubListId id = sub.EndSubList();
        page.DrawList(id);
        DisplayList list = page.Build();

        Assert.AreEqual(1, list.Resources[id].CommandCount);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(4, sink.Diagnostics[0].Location?.PageIndex);
    }

    [TestMethod]
    public void ADroppedCommandLeavesTheBuilderAndItsResourcesUnchanged()
    {
        (DisplayListBuilder builder, _, _) = NewRecording();
        PaintId paint = builder.AddPaint(Linear(s_singular));
        builder.FillPath(new PathId(0), paint);

        DisplayList list = builder.Build();

        Assert.AreEqual(0, list.CommandCount);
        Assert.AreEqual(1, list.Resources.PaintCount);
    }
}
