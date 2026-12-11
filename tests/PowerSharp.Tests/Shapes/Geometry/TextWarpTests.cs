// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Preset text-warp evaluation (T09.03.08, FR-SHP-150 to FR-SHP-152, TR-SHP-009): all 41 warps at three sizes with default, minimum,
/// maximum and out-of-range adjust values evaluate without diagnostics and equal an independent evaluation of
/// <c>presetTextWarpDefinitions.xml</c> (<see cref="ReferenceGeometry"/>): guides, handles and the segments of every path without an
/// arc (the first point of paths with one); and golden envelopes of <c>textPlain</c>, <c>textStop</c> and <c>textCanUp</c> computed by
/// hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-150")]
[Requirement("FR-SHP-151")]
[Requirement("FR-SHP-152")]
[Requirement("TR-SHP-009")]
public sealed class TextWarpTests
{
    private static readonly (long Width, long Height)[] s_sizes =
    [
        (914_400, 914_400),
        (2_743_200, 914_400),
        (914_400, 2_743_200),
    ];

    private static readonly Length s_inch = new(914_400);
    private static readonly Length s_wide = new(2_743_200);

    private static GeometryGuide Declare(string name, long value)
    {
        return new GeometryGuide(name, new GuideFormula(GuideOperator.Value, GeometryValue.Of(value)));
    }

    private static bool Close(double expected, double actual)
    {
        return expected.Equals(actual) || Math.Abs(expected - actual) <= 1e-4 + (1e-7 * Math.Max(Math.Abs(expected), Math.Abs(actual)));
    }

    private static void AreClose(double expected, double actual, string what)
    {
        Assert.IsTrue(Close(expected, actual), $"{what}: expected {expected.ToString("R", CultureInfo.InvariantCulture)}, was {actual.ToString("R", CultureInfo.InvariantCulture)}");
    }

    private static void Check(PresetTextWarp warp, GeometryGuide[] declared, long width, long height, string label, List<string> failures)
    {
        var sink = new CollectingDiagnosticsSink();
        EvaluatedTextWarp w = GeometryEvaluator.EvaluateWarp(warp, declared, new Length(width), new Length(height), new DiagnosticsReporter(sink));
        label = $"{label} {width}x{height}";
        if (sink.Count != 0)
        {
            failures.Add($"{label}: diagnostics {string.Join(",", sink.Diagnostics.Select(static d => d.Code.Value))}");
            return;
        }

        if (warp == PresetTextWarp.NoShape)
        {
            // The attachment has no definition for textNoShape: it has no envelope.
            Assert.IsEmpty(w.Paths, label);
            Assert.IsEmpty(w.Handles, label);
            return;
        }

        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (GeometryGuide guide in declared)
        {
            values[guide.Name] = guide.Formula.A.Literal;
        }

        ReferenceGeometry.Evaluation expected = ReferenceGeometry.Find(ReferenceGeometry.Warps, PresetTextWarpTokens.ToToken(warp))!.Evaluate(width, height, values);
        foreach (string name in expected.Defined)
        {
            AreClose(expected.Values[name], w.GetGuide(name), $"{label} guide {name}");
        }

        Assert.HasCount(expected.Handles.Count, w.Handles, label + " handles");
        for (int i = 0; i < expected.Handles.Count; i++)
        {
            ReferenceGeometry.ReferenceHandle e = expected.Handles[i];
            Assert.AreEqual(e.Polar ? HandleKind.Polar : HandleKind.XY, w.Handles[i].Kind);
            AreClose(e.X, w.Handles[i].X, $"{label} handle {i} x");
            AreClose(e.Y, w.Handles[i].Y, $"{label} handle {i} y");
            Assert.AreEqual(e.First.Guide, w.Handles[i].First.Guide);
            Assert.AreEqual(e.Second.Guide, w.Handles[i].Second.Guide);
            Assert.AreEqual(e.First.Minimum, w.Handles[i].First.Minimum);
            Assert.AreEqual(e.Second.Maximum, w.Handles[i].Second.Maximum);
        }

        Assert.HasCount(expected.Paths.Count, w.Paths, label + " paths");
        for (int p = 0; p < expected.Paths.Count; p++)
        {
            ReferenceGeometry.ReferencePath path = expected.Paths[p];
            IReadOnlyList<EvaluatedSegment> segments = w.Paths[p].Segments;
            Assert.AreEqual(SegmentKind.MoveTo, segments[0].Kind, label);
            AreClose(path.Commands[0].Points[0], segments[0].X1, $"{label} path {p} start x");
            AreClose(path.Commands[0].Points[1], segments[0].Y1, $"{label} path {p} start y");
            if (path.HasArc)
            {
                continue;
            }

            Assert.HasCount(path.Commands.Count, segments, $"{label} path {p} segments");
            for (int s = 0; s < segments.Count; s++)
            {
                (string kind, double[] points) = path.Commands[s];
                EvaluatedSegment segment = segments[s];
                double[] actual = [segment.X1, segment.Y1, segment.X2, segment.Y2, segment.X3, segment.Y3];
                SegmentKind expectedKind = kind switch
                {
                    "moveTo" => SegmentKind.MoveTo,
                    "lnTo" => SegmentKind.LineTo,
                    "quadBezTo" => SegmentKind.QuadTo,
                    "cubicBezTo" => SegmentKind.CubicTo,
                    _ => SegmentKind.Close,
                };
                Assert.AreEqual(expectedKind, segment.Kind, $"{label} path {p} segment {s}");
                for (int k = 0; k < points.Length; k++)
                {
                    AreClose(points[k], actual[k], $"{label} path {p} segment {s} coordinate {k}");
                }
            }
        }

        Assert.IsTrue(double.IsFinite(w.PathBounds.Left + w.PathBounds.Top + w.PathBounds.Right + w.PathBounds.Bottom), label + " bounds");
    }

    [TestMethod]
    public void EveryWarp_AtThreeSizes_MatchesTheDefinitionForDefaultLimitAndOutOfRangeAdjustValues()
    {
        var failures = new List<string>();
        for (int i = 0; i < PresetTextWarpTokens.Count; i++)
        {
            var warp = (PresetTextWarp)i;
            foreach ((long width, long height) in s_sizes)
            {
                Check(warp, [], width, height, warp + " default", failures);
                EvaluatedTextWarp defaults = GeometryEvaluator.EvaluateWarp(warp, [], new Length(width), new Length(height));
                var names = defaults.Handles
                    .SelectMany(static h => new[] { h.First, h.Second })
                    .Where(static b => b.Guide is not null)
                    .Select(static b => b)
                    .ToList();
                foreach (bool maximum in new[] { false, true })
                {
                    GeometryGuide[] limits =
                    [
                        .. names.Where(b => (maximum ? b.Maximum : b.Minimum) is not null)
                            .Select(b => Declare(b.Guide!, (long)Math.Round((maximum ? b.Maximum : b.Minimum)!.Value))),
                    ];
                    Check(warp, limits, width, height, warp + (maximum ? " max" : " min"), failures);
                }

                foreach (long extreme in new long[] { -2_000_000_000, 2_000_000_000 })
                {
                    GeometryGuide[] wild = [.. names.Select(static b => b.Guide!).Distinct().Select(n => Declare(n, extreme))];
                    Check(warp, wild, width, height, $"{warp} adjust {extreme}", failures);
                }
            }
        }

        Assert.IsEmpty(failures, Environment.NewLine + string.Join(Environment.NewLine, failures.Take(40)));
    }

    [TestMethod]
    public void NoShape_HasNoEnvelope_AndUnknownIsTreatedAsNoShape()
    {
        EvaluatedTextWarp none = GeometryEvaluator.EvaluateWarp(PresetTextWarp.NoShape, [], s_wide, s_inch);
        EvaluatedTextWarp unknown = GeometryEvaluator.EvaluateWarp(PresetTextWarp.Unknown, [], s_wide, s_inch);

        Assert.IsEmpty(none.Paths);
        Assert.IsEmpty(none.Handles);
        Assert.AreEqual(EvaluatedRect.Empty, none.PathBounds);
        Assert.IsEmpty(unknown.Paths);
        Assert.AreEqual(PresetTextWarp.Unknown, unknown.Warp);
    }

    [TestMethod]
    public void EveryWarpOtherThanNoShape_HasAnEnvelopeAndAHandle()
    {
        for (int i = 1; i < PresetTextWarpTokens.Count; i++)
        {
            EvaluatedTextWarp w = GeometryEvaluator.EvaluateWarp((PresetTextWarp)i, [], s_wide, s_inch);

            Assert.IsNotEmpty(w.Paths, ((PresetTextWarp)i).ToString());
            Assert.AreEqual((PresetTextWarp)i, w.Warp);
        }
    }

    [TestMethod]
    public void Plain_HasTheUpperAndLowerEdgeAndFollowsAdj()
    {
        // adj 50000: mid = a * w / 100000 = hc, so the edges are the full width.
        EvaluatedTextWarp w = GeometryEvaluator.EvaluateWarp(PresetTextWarp.Plain, [], s_wide, s_inch);

        Assert.HasCount(2, w.Paths);
        IsLine(w.Paths[0], 0, 0, 2_743_200, 0);
        IsLine(w.Paths[1], 0, 914_400, 2_743_200, 914_400);
        Assert.AreEqual(new EvaluatedRect(0, 0, 2_743_200, 914_400), w.PathBounds);
        EvaluatedHandle handle = Assert.ContainsSingle(w.Handles);
        Assert.AreEqual(1_371_600, handle.X, 1e-6);
        Assert.AreEqual(914_400, handle.Y, 1e-6);
        Assert.AreEqual("adj", handle.First.Guide);
        Assert.AreEqual(30_000.0, handle.First.Minimum);
        Assert.AreEqual(70_000.0, handle.First.Maximum);

        // adj 70000: mid = 1920240 is right of the centre, so the upper edge starts at the left and ends at xr = 2 * dr... = 1645920 and
        // the lower edge runs from xl = 1097280 to the right.
        EvaluatedTextWarp right = GeometryEvaluator.EvaluateWarp(PresetTextWarp.Plain, [Declare("adj", 70_000)], s_wide, s_inch);
        IsLine(right.Paths[0], 0, 0, 1_645_920, 0);
        IsLine(right.Paths[1], 1_097_280, 914_400, 2_743_200, 914_400);
    }

    [TestMethod]
    public void Plain_AdjustValueOutOfRangeIsLimitedByThePinGuideOnly()
    {
        EvaluatedTextWarp wild = GeometryEvaluator.EvaluateWarp(PresetTextWarp.Plain, [Declare("adj", 900_000), Declare("unknown", 5)], s_wide, s_inch);
        EvaluatedTextWarp limit = GeometryEvaluator.EvaluateWarp(PresetTextWarp.Plain, [Declare("adj", 70_000)], s_wide, s_inch);

        Assert.AreEqual(900_000.0, wild.GetGuide("adj"));
        Assert.AreEqual(70_000.0, wild.GetGuide("a"));
        CollectionAssert.AreEqual(limit.Paths[0].Segments.ToArray(), wild.Paths[0].Segments.ToArray());
        CollectionAssert.AreEqual(limit.Paths[1].Segments.ToArray(), wild.Paths[1].Segments.ToArray());
        Assert.AreEqual(900_000.0, GeometryEvaluator.EvaluateWarp(PresetTextWarp.Plain, [Declare("adj", 1), Declare("adj", 900_000)], s_wide, s_inch).GetGuide("adj"));
    }

    [TestMethod]
    public void Stop_EnvelopeIsTheOctagonEdges()
    {
        // adj 25000 at 914400 x 914400: dx = w / 3 = 304800, dy = a * h / 100000 = 228600.
        EvaluatedTextWarp w = GeometryEvaluator.EvaluateWarp(PresetTextWarp.Stop, [], s_inch, s_inch);

        Assert.HasCount(2, w.Paths);
        Assert.HasCount(4, w.Paths[0].Segments);
        IsPoint(w.Paths[0].Segments[0], SegmentKind.MoveTo, 0, 228_600);
        IsPoint(w.Paths[0].Segments[1], SegmentKind.LineTo, 304_800, 0);
        IsPoint(w.Paths[0].Segments[2], SegmentKind.LineTo, 609_600, 0);
        IsPoint(w.Paths[0].Segments[3], SegmentKind.LineTo, 914_400, 228_600);
        IsPoint(w.Paths[1].Segments[0], SegmentKind.MoveTo, 0, 685_800);
        IsPoint(w.Paths[1].Segments[1], SegmentKind.LineTo, 304_800, 914_400);
        IsPoint(w.Paths[1].Segments[2], SegmentKind.LineTo, 609_600, 914_400);
        IsPoint(w.Paths[1].Segments[3], SegmentKind.LineTo, 914_400, 685_800);
        EvaluatedHandle handle = Assert.ContainsSingle(w.Handles);
        Assert.AreEqual(0.0, handle.X, 1e-6);
        Assert.AreEqual(228_600.0, handle.Y, 1e-6);
        Assert.AreEqual("adj", handle.Second.Guide);
        Assert.AreEqual(14_286.0, handle.Second.Minimum);
        Assert.AreEqual(50_000.0, handle.Second.Maximum);
    }

    [TestMethod]
    public void CanUp_EnvelopeIsTwoArcsWithTheirStartPointsOnTheSideEdge()
    {
        // adj 85714: dy1 = a * h / 100000, dy = h - dy1 is the vertical radius, and the arcs start at (l, t + dy) and (l, b).
        EvaluatedTextWarp w = GeometryEvaluator.EvaluateWarp(PresetTextWarp.CanUp, [], s_inch, s_inch);

        Assert.HasCount(2, w.Paths);
        double dy = 914_400 - (914_400.0 * 85_714 / 100_000);
        Assert.AreEqual(0.0, w.Paths[0].Segments[0].X1, 1e-6);
        Assert.AreEqual(dy, w.Paths[0].Segments[0].Y1, 1e-6);
        Assert.AreEqual(914_400.0, w.Paths[1].Segments[0].Y1, 1e-6);
        // A half turn from cd2 through cd4... to the right side at the same height (a half ellipse of width w, in two cubics of 90 degrees).
        EvaluatedSegment[] arc = [.. w.Paths[0].Segments.Skip(1)];
        Assert.HasCount(2, arc);
        Assert.IsTrue(arc.All(static s => s.Kind == SegmentKind.CubicTo));
        Assert.AreEqual(914_400.0, arc[1].X3, 1e-3);
        Assert.AreEqual(dy, arc[1].Y3, 1e-3);
    }

    [TestMethod]
    public void ArchUp_HasPolarHandleOnTheArc()
    {
        // textArchUp: a single path, an arc; the handle is polar, bound to adj as an angle.
        EvaluatedTextWarp w = GeometryEvaluator.EvaluateWarp(PresetTextWarp.ArchUp, [], s_inch, s_inch);

        Assert.HasCount(1, w.Paths);
        EvaluatedHandle handle = Assert.ContainsSingle(w.Handles);
        Assert.AreEqual(HandleKind.Polar, handle.Kind);
        Assert.AreEqual("adj", handle.Second.Guide);
        Assert.AreEqual(0.0, handle.Second.Minimum);
        Assert.AreEqual(21_599_999.0, handle.Second.Maximum);
    }

    [TestMethod]
    public void EvaluateWarp_RejectsNullAndOutOfRangeArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => GeometryEvaluator.EvaluateWarp(PresetTextWarp.Plain, null!, s_inch, s_inch));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GeometryEvaluator.EvaluateWarp((PresetTextWarp)99, [], s_inch, s_inch));
        Assert.ThrowsExactly<ArgumentException>(() => GeometryEvaluator.EvaluateWarp(PresetTextWarp.Plain, [], s_inch, s_inch).GetGuide("nope"));
    }

    [TestMethod]
    public void Evaluation_IsDeterministicAndSharesNothingMutable()
    {
        EvaluatedTextWarp a = GeometryEvaluator.EvaluateWarp(PresetTextWarp.Wave1, [Declare("adj1", 12_000)], s_wide, s_inch);
        EvaluatedTextWarp b = GeometryEvaluator.EvaluateWarp(PresetTextWarp.Wave1, [Declare("adj1", 12_000)], s_wide, s_inch);

        Assert.HasCount(b.Paths.Count, a.Paths);
        for (int i = 0; i < a.Paths.Count; i++)
        {
            CollectionAssert.AreEqual(a.Paths[i].Segments.ToArray(), b.Paths[i].Segments.ToArray());
        }

        Assert.AreEqual(a.PathBounds, b.PathBounds);
    }

    private static void IsPoint(EvaluatedSegment segment, SegmentKind kind, double x, double y)
    {
        Assert.AreEqual(kind, segment.Kind);
        Assert.AreEqual(x, segment.X1, 1e-6);
        Assert.AreEqual(y, segment.Y1, 1e-6);
    }

    private static void IsLine(EvaluatedPath path, double x1, double y1, double x2, double y2)
    {
        Assert.HasCount(2, path.Segments);
        IsPoint(path.Segments[0], SegmentKind.MoveTo, x1, y1);
        IsPoint(path.Segments[1], SegmentKind.LineTo, x2, y2);
    }
}
