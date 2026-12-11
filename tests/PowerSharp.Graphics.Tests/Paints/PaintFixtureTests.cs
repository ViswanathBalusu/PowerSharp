// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paints;

// T03.04.06 (TR-DLS-005): the analytic fixtures under tests/fixtures/paints list, for every paint kind, the colors that a paint has at sample
// points, derived from closed forms (ISO 32000-2 8.7.4.5, spec 03 sections 4.3 and 6.5) and not from the evaluators. These tests prove that the
// managed reference evaluators agree with the files; the rasterizer tests of E25 and the native-core tests of E26 read the same files, so every
// implementation is held to the same numbers. PaintFixtureLoader builds real Paint objects from the JSON, which is also how E25 gets them.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DLS-005")]
[Requirement("FR-DLS-033")]
public sealed class PaintFixtureTests
{
    private static readonly Lazy<IReadOnlyList<PaintFixtureCase>> s_cases = new(() => PaintFixtureLoader.LoadAll());

    public static IEnumerable<object[]> Cases()
    {
        foreach (PaintFixtureCase fixture in s_cases.Value)
        {
            yield return [fixture];
        }
    }

    public static string CaseName(MethodInfo method, object[] data)
    {
        return ((PaintFixtureCase)data[0]).DisplayName;
    }

    // ------------------------------------------------------------------ the evaluators against the files

    [TestMethod]
    [DynamicData(nameof(Cases), DynamicDataDisplayName = nameof(CaseName))]
    public void Evaluator_ReturnsTheAnalyticColorAtEverySample(PaintFixtureCase fixture)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        Func<PointF, ColorF> evaluate = CreateEvaluator(fixture, budget, out IDisposable? owner);
        using (owner)
        {
            var failures = new List<string>();
            foreach (PaintFixtureSample sample in fixture.Samples)
            {
                ColorF actual = evaluate(sample.Point);
                if (!Near(sample.Expected, actual, sample.Tolerance))
                {
                    string boundary = sample.IsBoundary ? " (boundary sample)" : string.Empty;
                    failures.Add($"at {sample.Point}{boundary}: expected {Describe(sample.Expected)} but the evaluator returned {Describe(actual)} (tolerance {sample.Tolerance}); {sample.Note}");
                }
            }

            Assert.AreEqual(0, failures.Count, $"{fixture.DisplayName}: {fixture.Description}{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        }
    }

    // ------------------------------------------------------------------ coverage of the files

    [TestMethod]
    public void Fixtures_CoverEveryPaintKindWithSamples()
    {
        IReadOnlyList<PaintFixtureCase> cases = s_cases.Value;

        foreach (PaintKind kind in new[] { PaintKind.Solid, PaintKind.LinearGradient, PaintKind.RadialGradient, PaintKind.SweepGradient, PaintKind.RectGradient, PaintKind.ShapeGradient, PaintKind.Pattern, PaintKind.Image })
        {
            PaintFixtureCase[] ofKind = cases.Where(c => c.Kind == kind).ToArray();
            Assert.IsGreaterThanOrEqualTo(3, ofKind.Length, $"{kind} needs at least 3 cases.");
            int minimum = kind == PaintKind.Solid ? 5 : 15;
            Assert.IsGreaterThanOrEqualTo(minimum, ofKind.Sum(c => c.Samples.Count), $"{kind} needs at least {minimum} samples.");
        }

        Assert.IsGreaterThanOrEqualTo(400, cases.Sum(c => c.Samples.Count), "The fixtures should hold several hundred samples.");
        Assert.AreEqual(cases.Count, cases.Select(c => c.DisplayName).Distinct(StringComparer.Ordinal).Count(), "Case names must be unique.");
    }

    [TestMethod]
    public void Fixtures_CoverEveryExtendModeOfLinearRadialAndSweepGradients()
    {
        foreach (PaintKind kind in new[] { PaintKind.LinearGradient, PaintKind.RadialGradient, PaintKind.SweepGradient })
        {
            var modes = new HashSet<ExtendMode>();
            foreach (PaintFixtureCase fixture in s_cases.Value.Where(c => c.Kind == kind))
            {
                modes.Add(fixture.Paint switch { LinearGradientPaint linear => linear.Extend, SweepGradientPaint sweep => sweep.Extend, _ => ((RadialGradientPaint)fixture.Paint).Extend });
            }

            CollectionAssert.AreEquivalent(new[] { ExtendMode.Pad, ExtendMode.Repeat, ExtendMode.Reflect }, modes.ToArray(), $"{kind}");
        }
    }

    [TestMethod]
    public void Fixtures_CoverTheStopBoundaryExtendAndFocusRegionsOfGradients()
    {
        IReadOnlyList<PaintFixtureCase> cases = s_cases.Value;

        // Stop boundaries: a three-stop ramp with samples at the offsets, and a hard stop.
        PaintFixtureCase threeStops = Find(cases, "linear-gradient.json", "three-stops-boundaries");
        Assert.AreEqual(3, ((LinearGradientPaint)threeStops.Paint).Stops.Count);
        Assert.IsTrue(threeStops.Samples.Any(s => s.Point.X == 4f), "A sample at the middle stop (offset 0.4) is required.");
        Assert.IsTrue(Find(cases, "linear-gradient.json", "hard-stop").Samples.Any(s => s.IsBoundary));

        // Extend regions: samples before the first and after the last stop in each mode.
        foreach (string mode in new[] { "pad", "repeat", "reflect" })
        {
            PaintFixtureCase two = Find(cases, "linear-gradient.json", "two-stops-" + mode);
            Assert.IsTrue(two.Samples.Any(s => s.Point.X < 0f), $"{mode}: a sample before the start is required.");
            Assert.IsTrue(two.Samples.Any(s => s.Point.X > 10f), $"{mode}: a sample after the end is required.");
        }

        // Focus regions: the focal point itself, a focal point on and outside the end circle, and uncovered points.
        PaintFixtureCase inside = Find(cases, "radial-gradient.json", "focal-inside-pad");
        Assert.IsTrue(inside.Samples.Any(s => s.Point.X == 2f && s.Point.Y == 0f), "The focal point itself is required.");
        Assert.IsTrue(Find(cases, "radial-gradient.json", "focal-on-edge").Samples.Any(s => s.Expected.A == 0f), "Uncovered points are required for a focal point on the end circle.");
        Assert.IsTrue(Find(cases, "radial-gradient.json", "focal-outside-cone").Samples.Any(s => s.Expected.A == 0f), "Uncovered points are required for a focal point outside the end circle.");
        PaintFixtureCase rect = Find(cases, "rect-gradient.json", "black-to-white");
        Assert.IsTrue(rect.Samples.Any(s => s.Expected.R == 0f) && rect.Samples.Any(s => s.Expected.R == 1f), "Rect gradient needs t = 0 (focus) and t = 1 (bounds) samples.");
        PaintFixtureCase shape = Find(cases, "shape-gradient.json", "rectangle-boundary");
        Assert.IsTrue(shape.Samples.Any(s => s.Expected.R == 0f) && shape.Samples.Any(s => s.Expected.R == 1f), "Shape gradient needs t = 0 (focus) and t = 1 (boundary) samples.");
    }

    [TestMethod]
    public void Fixtures_CoverEveryTileModeAndAlignmentOfImagePaints()
    {
        var modes = new HashSet<ImageTileMode>();
        var alignments = new HashSet<ImageAlignment>();
        foreach (PaintFixtureCase fixture in s_cases.Value.Where(c => c.Kind == PaintKind.Image))
        {
            var paint = (ImagePaint)fixture.Paint;
            modes.Add(paint.TileMode);
            alignments.Add(paint.Alignment);
        }

        Assert.AreEqual(Enum.GetValues<ImageTileMode>().Length, modes.Count, "Every tile mode needs a case.");
        Assert.AreEqual(Enum.GetValues<ImageAlignment>().Length, alignments.Count, "Every alignment needs a case.");
    }

    // ------------------------------------------------------------------ the loader

    [TestMethod]
    public void Loader_BuildsRealPaintsWithTheirResources()
    {
        PaintFixtureCase shape = Find(s_cases.Value, "shape-gradient.json", "rectangle-boundary");
        Assert.IsInstanceOfType<ShapeGradientPaint>(shape.Paint);
        Assert.AreEqual(new PathId(0), ((ShapeGradientPaint)shape.Paint).Boundary);
        Assert.IsNotNull(shape.Boundary);
        Assert.IsNull(shape.Image);

        PaintFixtureCase image = Find(s_cases.Value, "image-paint.json", "tile-nearest");
        Assert.IsInstanceOfType<ImagePaint>(image.Paint);
        Assert.IsNotNull(image.Image);
        Assert.AreEqual(4, image.Image.Width);
        Assert.AreEqual(8 * 4, image.Image.StraightPixels.Length);
        Assert.AreEqual(ImageInterpolation.Nearest, image.Interpolation);
        Assert.AreEqual(new RectangleF(0f, 0f, 100f, 100f), image.FillBox);
        Assert.AreEqual(image.Image.Resource.PixelSize, new Size2I(4, 2));
    }

    [TestMethod]
    [DataRow("""{ "format": "powersharp-paint-fixtures", "version": 1, "description": "d", "cases": [], "extra": 1 }""", "extra")]
    [DataRow("""{ "format": "other", "version": 1, "description": "d", "cases": [] }""", "format")]
    [DataRow("""{ "format": "powersharp-paint-fixtures", "version": 2, "description": "d", "cases": [] }""", "version")]
    [DataRow("""{ "format": "powersharp-paint-fixtures", "version": 1, "cases": [] }""", "description")]
    [DataRow("""{ "format": "powersharp-paint-fixtures", "version": 1, "description": "d", "cases": [ { "name": "c", "description": "d", "paint": { "kind": "conic" }, "tolerance": 1e-6, "samples": [] } ] }""", "kind")]
    [DataRow("""{ "format": "powersharp-paint-fixtures", "version": 1, "description": "d", "cases": [ { "name": "c", "description": "d", "paint": { "kind": "solid", "color": [1, 0, 0, 1] }, "tolerance": 1e-6, "samples": [] } ] }""", "samples")]
    [DataRow("""{ "format": "powersharp-paint-fixtures", "version": 1, "description": "d", "cases": [ { "name": "c", "description": "d", "paint": { "kind": "solid", "color": [1, 0, 0] }, "tolerance": 1e-6, "samples": [ { "at": [0, 0], "expect": [1, 0, 0, 1] } ] } ] }""", "color")]
    [DataRow("""{ "format": "powersharp-paint-fixtures", "version": 1, "description": "d", "cases": [ { "name": "c", "description": "d", "paint": { "kind": "solid", "color": [1, 0, 0, 1] }, "tolerance": 1e-6, "samples": [ { "at": [0, 0], "expect": [1, 0, 0, 1], "typo": 1 } ] } ] }""", "typo")]
    [DataRow("""{ "format": "powersharp-paint-fixtures", "version": 1, "description": "d", "cases": [ { "name": "c", "description": "d", "paint": { "kind": "image", "image": "missing", "tileMode": "tile", "alignment": "center", "scale": [1, 1] }, "tolerance": 1e-6, "samples": [ { "at": [0, 0], "expect": [1, 0, 0, 1] } ] } ] }""", "image")]
    [DataRow("""{ "format": "powersharp-paint-fixtures", "version": 1, "description": "d", "cases": [ { "name": "c", "description": "d", "paint": { "kind": "linear", "start": [0, 0], "end": [1, 0], "stops": [], "extend": "wrap", "space": "srgb", "alpha": "straight" }, "tolerance": 1e-6, "samples": [ { "at": [0, 0], "expect": [1, 0, 0, 1] } ] } ] }""", "stops")]
    public void Loader_RejectsMalformedFiles(string json, string property)
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText("bad.json", json);

        InvalidDataException ex = Assert.Throws<InvalidDataException>(() => PaintFixtureLoader.Load(path));

        StringAssert.Contains(ex.Message, "bad.json");
        StringAssert.Contains(ex.Message, property);
    }

    [TestMethod]
    public void Loader_RejectsDuplicateCaseNamesAndTrailingCommas()
    {
        using var directory = new TestTempDirectory();
        const string Case = """{ "name": "c", "description": "d", "paint": { "kind": "solid", "color": [1, 0, 0, 1] }, "tolerance": 1e-6, "samples": [ { "at": [0, 0], "expect": [1, 0, 0, 1] } ] }""";
        string duplicate = directory.WriteAllText("duplicate.json", $$"""{ "format": "powersharp-paint-fixtures", "version": 1, "description": "d", "cases": [ {{Case}}, {{Case}} ] }""");
        string comma = directory.WriteAllText("comma.json", $$"""{ "format": "powersharp-paint-fixtures", "version": 1, "description": "d", "cases": [ {{Case}}, ] }""");

        StringAssert.Contains(Assert.Throws<InvalidDataException>(() => PaintFixtureLoader.Load(duplicate)).Message, "twice");
        Assert.Throws<InvalidDataException>(() => PaintFixtureLoader.Load(comma));
    }

    [TestMethod]
    public void Loader_ReadsASmallValidFile()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText(
            "ok.json",
            """
            { "format": "powersharp-paint-fixtures", "version": 1, "description": "d",
              "cases": [ { "name": "c", "description": "d",
                "paint": { "kind": "linear", "start": [0, 0], "end": [10, 0], "stops": [ { "offset": 0, "color": [0, 0, 0, 1] }, { "offset": 1, "color": [1, 1, 1, 1] } ], "extend": "reflect", "space": "linear-srgb", "alpha": "straight", "transform": [2, 0, 0, 2, 1, 1] },
                "tolerance": 1e-5,
                "samples": [ { "at": [5, 0], "expect": [0.5, 0.5, 0.5, 1], "tolerance": 0.01, "boundary": true, "note": "n" } ] } ] }
            """);

        IReadOnlyList<PaintFixtureCase> cases = PaintFixtureLoader.Load(path);

        Assert.AreEqual(1, cases.Count);
        var paint = (LinearGradientPaint)cases[0].Paint;
        Assert.AreEqual(ExtendMode.Reflect, paint.Extend);
        Assert.AreEqual(GradientSpace.LinearSrgb, paint.Space);
        Assert.AreEqual(AlphaInterpolation.Straight, paint.AlphaInterpolation);
        Assert.AreEqual(new System.Numerics.Matrix3x2(2f, 0f, 0f, 2f, 1f, 1f), paint.Transform);
        PaintFixtureSample sample = cases[0].Samples.Single();
        Assert.AreEqual(0.01f, sample.Tolerance);
        Assert.IsTrue(sample.IsBoundary);
        Assert.AreEqual("n", sample.Note);
        Assert.AreEqual("ok.json/c", cases[0].DisplayName);
    }

    // ------------------------------------------------------------------ helpers

    // Builds the function that evaluates a case at a point with the reference evaluator of its paint kind; owner holds what must be disposed.
    private static Func<PointF, ColorF> CreateEvaluator(PaintFixtureCase fixture, ResourceBudget budget, out IDisposable? owner)
    {
        owner = null;
        switch (fixture.Paint)
        {
            case ShapeGradientPaint:
                Path boundary = fixture.Boundary ?? throw new InvalidOperationException("A shape gradient case needs its boundary.");
                return point => PaintEvaluator.Evaluate(fixture.Paint, point, boundary);
            case ImagePaint imagePaint:
                {
                    PaintFixtureImage image = fixture.Image ?? throw new InvalidOperationException("An image paint case needs its image.");
                    var evaluator = new ImagePaintEvaluator(imagePaint, image.Resource, image.CreateMaterializer(budget.Buffers), fixture.FillBox, fixture.Interpolation);
                    owner = evaluator;
                    return evaluator.Evaluate;
                }

            case PatternPaint pattern:
                {
                    PaintFixtureImage image = fixture.Image ?? throw new InvalidOperationException("A pattern case needs its image.");
                    var images = ResourceTable.Create<ImageId, ImageResource>([image.Resource]);
                    var source = new ImageTileSource(images, image.CreateMaterializer(budget.Buffers), fixture.Interpolation);
                    owner = source;
                    return point => PatternEvaluator.Evaluate(pattern, point, source);
                }

            default:
                return point => PaintEvaluator.Evaluate(fixture.Paint, point);
        }
    }

    private static PaintFixtureCase Find(IReadOnlyList<PaintFixtureCase> cases, string file, string name)
    {
        return cases.Single(c => c.File == file && c.Name == name);
    }

    private static bool Near(ColorF expected, ColorF actual, float tolerance)
    {
        return Math.Abs(expected.R - actual.R) <= tolerance
            && Math.Abs(expected.G - actual.G) <= tolerance
            && Math.Abs(expected.B - actual.B) <= tolerance
            && Math.Abs(expected.A - actual.A) <= tolerance;
    }

    private static string Describe(ColorF color)
    {
        return FormattableString.Invariant($"({color.R:R}, {color.G:R}, {color.B:R}, {color.A:R})");
    }
}
