// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// <see cref="PresetGeometry.ToCustomGeometry"/> (T09.22.06, FR-SHP-089): all 187 presets, at sizes from a very flat shape to one
/// with no height, with default and with non-default adjust values, evaluate from the converted custom geometry to the outline,
/// connection sites and text rectangle of the preset within 1 EMU; the result has literal coordinates only; every path keeps its
/// fill mode and stroke flag, and has the shape size as its coordinate space so that the outline follows a resize.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-089")]
public sealed class PresetToCustomTests
{
    private const double Tolerance = 1.0;

    // The sizes in EMU: a plain one, a very flat one, one with no height, one with no width, a tall one, a slide, and a tiny one.
    private static readonly (long Width, long Height)[] s_sizes =
    [
        (3_000_000, 1_500_000),
        (9_144_000, 76_200),
        (4_572_000, 0),
        (0, 914_400),
        (914_400, 6_858_000),
        (12_192_000, 6_858_000),
        (7, 5),
    ];

    private static readonly PathFillMode[] s_ribbonFills = [PathFillMode.Normal, PathFillMode.DarkenLess, PathFillMode.None];
    private static readonly bool[] s_ribbonStrokes = [false, false, true];
    private static readonly bool[] s_ribbonExtrusions = [false, false, false];

    private enum AdjustKind
    {
        Default,
        Minimum,
        Maximum,
        Doubled,
    }

    private static IEnumerable<PresetShape> Presets()
    {
        return Enumerable.Range(0, PresetShapeTokens.Count).Select(static i => (PresetShape)i);
    }

    // The preset with every adjust value at its default, at the lower or the upper limit of its handle (the upper one kept to
    // 30,000,000 so that no coordinate is out of the range a literal holds), or at twice its default.
    private static PresetGeometry WithAdjustValues(PresetShape preset, AdjustKind kind, Length width, Length height)
    {
        var geometry = PresetGeometry.Create(preset);
        foreach (AdjustmentInfo info in geometry.DescribeAdjustments(width, height))
        {
            long value = kind switch
            {
                AdjustKind.Minimum => info.Minimum ?? info.DefaultValue,
                AdjustKind.Maximum => Math.Min(info.Maximum ?? info.DefaultValue, 30_000_000),
                AdjustKind.Doubled => info.DefaultValue * 2,
                _ => info.DefaultValue,
            };
            if (kind != AdjustKind.Default)
            {
                geometry = geometry.WithAdjustment(info.Name, value);
            }
        }

        return geometry;
    }

    private static void AssertLiteralOnly(CustomGeometry custom, string message)
    {
        Assert.IsEmpty(custom.AdjustValues, message);
        Assert.IsEmpty(custom.Guides, message);
        Assert.IsEmpty(custom.Handles, message);
        foreach (GeometryPath path in custom.Paths)
        {
            foreach (PathCommand command in path.Commands)
            {
                foreach (GeometryValue value in Values(command))
                {
                    Assert.IsTrue(value.IsLiteral, $"{message}: {command}");
                }
            }
        }

        foreach (ConnectionSite site in custom.ConnectionSites)
        {
            Assert.IsTrue(site.Angle.IsLiteral && site.Position.X.IsLiteral && site.Position.Y.IsLiteral, message);
        }

        if (custom.TextRect is { } rect)
        {
            Assert.IsTrue(rect.Left.IsLiteral && rect.Top.IsLiteral && rect.Right.IsLiteral && rect.Bottom.IsLiteral, message);
        }
    }

    private static IEnumerable<GeometryValue> Values(PathCommand command)
    {
        return command switch
        {
            MoveToCommand m => [m.Point.X, m.Point.Y],
            LineToCommand l => [l.Point.X, l.Point.Y],
            QuadraticBezierToCommand q => [q.Control.X, q.Control.Y, q.End.X, q.End.Y],
            CubicBezierToCommand c => [c.Control1.X, c.Control1.Y, c.Control2.X, c.Control2.Y, c.End.X, c.End.Y],
            ArcToCommand a => [a.WidthRadius, a.HeightRadius, a.StartAngle, a.SwingAngle],
            _ => [],
        };
    }

    private static void AssertNear(double expected, double actual, string message)
    {
        Assert.IsLessThanOrEqualTo(Tolerance, Math.Abs(expected - actual), $"{message}: {expected} against {actual}");
    }

    private static void AssertSameOutline(EvaluatedGeometry expected, EvaluatedGeometry actual, string message, double tolerance, double scaleX = 1.0, double scaleY = 1.0)
    {
        Assert.HasCount(expected.Paths.Count, actual.Paths, $"{message}: paths");
        for (int p = 0; p < expected.Paths.Count; p++)
        {
            EvaluatedPath e = expected.Paths[p];
            EvaluatedPath a = actual.Paths[p];
            Assert.AreEqual(e.Fill, a.Fill, $"{message}: path {p} fill");
            Assert.AreEqual(e.Stroke, a.Stroke, $"{message}: path {p} stroke");
            Assert.AreEqual(e.ExtrusionOk, a.ExtrusionOk, $"{message}: path {p} extrusion");
            Assert.HasCount(e.Segments.Count, a.Segments, $"{message}: path {p} segments");
            for (int s = 0; s < e.Segments.Count; s++)
            {
                EvaluatedSegment x = e.Segments[s];
                EvaluatedSegment y = a.Segments[s];
                string where = $"{message}: path {p} segment {s} {x.Kind}";
                Assert.AreEqual(x.Kind, y.Kind, where);
                foreach ((double u, double v) in new[]
                {
                    (x.X1 * scaleX, y.X1), (x.Y1 * scaleY, y.Y1), (x.X2 * scaleX, y.X2), (x.Y2 * scaleY, y.Y2), (x.X3 * scaleX, y.X3), (x.Y3 * scaleY, y.Y3),
                })
                {
                    Assert.IsLessThanOrEqualTo(tolerance, Math.Abs(u - v), $"{where}: {u} against {v}");
                }
            }
        }

        Assert.IsLessThanOrEqualTo(tolerance, Math.Abs((expected.PathBounds.Left * scaleX) - actual.PathBounds.Left), $"{message}: bounds left");
        Assert.IsLessThanOrEqualTo(tolerance, Math.Abs((expected.PathBounds.Top * scaleY) - actual.PathBounds.Top), $"{message}: bounds top");
        Assert.IsLessThanOrEqualTo(tolerance, Math.Abs((expected.PathBounds.Right * scaleX) - actual.PathBounds.Right), $"{message}: bounds right");
        Assert.IsLessThanOrEqualTo(tolerance, Math.Abs((expected.PathBounds.Bottom * scaleY) - actual.PathBounds.Bottom), $"{message}: bounds bottom");
    }

    private static void AssertSameSitesAndTextRect(EvaluatedGeometry expected, EvaluatedGeometry actual, string message)
    {
        Assert.HasCount(expected.ConnectionSites.Count, actual.ConnectionSites, $"{message}: sites");
        for (int i = 0; i < expected.ConnectionSites.Count; i++)
        {
            EvaluatedConnectionSite e = expected.ConnectionSites[i];
            EvaluatedConnectionSite a = actual.ConnectionSites[i];
            AssertNear(e.X, a.X, $"{message}: site {i} x");
            AssertNear(e.Y, a.Y, $"{message}: site {i} y");

            // The direction is rounded to 60,000ths of a degree (1.5e-7 radians at most); compare around the full turn.
            double turn = Math.Abs(e.Direction - a.Direction);
            Assert.IsLessThanOrEqualTo(1e-6, Math.Min(turn, (2.0 * Math.PI) - turn), $"{message}: site {i} direction {e.Direction} against {a.Direction}");
        }

        AssertNear(expected.TextRect.Left, actual.TextRect.Left, $"{message}: text left");
        AssertNear(expected.TextRect.Top, actual.TextRect.Top, $"{message}: text top");
        AssertNear(expected.TextRect.Right, actual.TextRect.Right, $"{message}: text right");
        AssertNear(expected.TextRect.Bottom, actual.TextRect.Bottom, $"{message}: text bottom");
    }

    // ------------------------------------------------------------------ all presets

    [TestMethod]
    public void AllPresets_AtSeveralSizes_EvaluateToThePresetWithin1Emu_WithDefaultAdjustValues()
    {
        AssertAllPresets(AdjustKind.Default);
    }

    [TestMethod]
    public void AllPresets_AtSeveralSizes_EvaluateToThePresetWithin1Emu_WithTheLowerLimitsOfTheHandles()
    {
        AssertAllPresets(AdjustKind.Minimum);
    }

    [TestMethod]
    public void AllPresets_AtSeveralSizes_EvaluateToThePresetWithin1Emu_WithTheUpperLimitsOfTheHandles()
    {
        AssertAllPresets(AdjustKind.Maximum);
    }

    [TestMethod]
    public void AllPresets_AtSeveralSizes_EvaluateToThePresetWithin1Emu_WithDoubledAdjustValues()
    {
        AssertAllPresets(AdjustKind.Doubled);
    }

    private static void AssertAllPresets(AdjustKind kind)
    {
        int converted = 0;
        foreach (PresetShape preset in Presets())
        {
            foreach ((long w, long h) in s_sizes)
            {
                var width = new Length(w);
                var height = new Length(h);
                PresetGeometry geometry = WithAdjustValues(preset, kind, width, height);
                string message = $"{preset} {kind} {w} x {h}";

                var custom = geometry.ToCustomGeometry(width, height);

                AssertLiteralOnly(custom, message);
                Assert.IsTrue(custom.TryValidate(out string? problem), $"{message}: {problem}");
                EvaluatedGeometry expected = GeometryEvaluator.Evaluate(geometry, width, height);
                EvaluatedGeometry actual = GeometryEvaluator.Evaluate(custom, width, height);
                AssertSameOutline(expected, actual, message, Tolerance);
                AssertSameSitesAndTextRect(expected, actual, message);
                converted++;
            }
        }

        Assert.AreEqual(PresetShapeTokens.Count * s_sizes.Length, converted);
    }

    [TestMethod]
    public void TheNumberOfPresets_Is187()
    {
        Assert.AreEqual(187, PresetShapeTokens.Count);
    }

    // ------------------------------------------------------------------ what is kept

    [TestMethod]
    public void EveryPath_KeepsItsFillStrokeAndExtrusionFlags_AndHasTheShapeSizeAsItsCoordinateSpace()
    {
        var width = new Length(3_000_000);
        var height = new Length(1_500_000);
        foreach (PresetShape preset in Presets())
        {
            CompiledPath[] definition = GeometryBody.ForPreset(preset).Paths;
            var custom = PresetGeometry.Create(preset).ToCustomGeometry(width, height);

            Assert.HasCount(definition.Length, custom.Paths, preset.ToString());
            for (int i = 0; i < definition.Length; i++)
            {
                string message = $"{preset} path {i}";
                Assert.AreEqual(definition[i].Fill, custom.Paths[i].Fill, message);
                Assert.AreEqual(definition[i].Stroke, custom.Paths[i].Stroke, message);
                Assert.AreEqual(definition[i].ExtrusionOk, custom.Paths[i].ExtrusionOk, message);

                // Also where the preset's path has no space of its own (roundRect) or one of 21,600 units (cloud).
                Assert.AreEqual(width.Emu, custom.Paths[i].Width, message);
                Assert.AreEqual(height.Emu, custom.Paths[i].Height, message);
            }
        }
    }

    [TestMethod]
    public void AnAxisWithoutExtent_HasNoCoordinateSpace()
    {
        var flat = PresetGeometry.Create(PresetShape.RoundRectangle).ToCustomGeometry(new Length(4_572_000), Length.Zero);
        var thin = PresetGeometry.Create(PresetShape.Cloud).ToCustomGeometry(Length.Zero, new Length(914_400));

        Assert.AreEqual(4_572_000L, flat.Paths[0].Width);
        Assert.AreEqual(0L, flat.Paths[0].Height);
        Assert.AreEqual(0L, thin.Paths[0].Width);
        Assert.AreEqual(914_400L, thin.Paths[0].Height);
    }

    [TestMethod]
    public void RoundRectangleAndARibbon_ResizedToTwiceTheWidthAndHalfTheHeight_ScaleTheirOutlines()
    {
        // The converted outline is the outline at the converted size, stretched: x by 2 and y by 0.5. It is not what the preset
        // would draw at the new size (the corners of roundRect would follow the short side). The literals are rounded at the converted
        // size, so the error is at most 0.5 EMU times the factor: 1 EMU in x.
        var width = new Length(1_000_000);
        var height = new Length(600_000);
        var resizedWidth = new Length(2_000_000);
        var resizedHeight = new Length(300_000);

        // roundRect has one path; ellipseRibbon has three, with curves, lines and different fill modes.
        foreach (PresetShape preset in new[] { PresetShape.RoundRectangle, PresetShape.EllipseRibbon, PresetShape.Cloud })
        {
            var geometry = PresetGeometry.Create(preset);
            var custom = geometry.ToCustomGeometry(width, height);

            AssertSameOutline(
                GeometryEvaluator.Evaluate(geometry, width, height),
                GeometryEvaluator.Evaluate(custom, resizedWidth, resizedHeight),
                $"{preset} stretched",
                1.0 + 1e-9,
                scaleX: 2.0,
                scaleY: 0.5);
        }

        Assert.AreEqual(3, PresetGeometry.Create(PresetShape.EllipseRibbon).ToCustomGeometry(width, height).Paths.Count);
    }

    [TestMethod]
    public void EllipseRibbon_KeepsItsThreePathsWithTheirFillModesAndStrokeFlags()
    {
        // presetShapeDefinitions.xml: a filled path without stroke, a darkenLess path without stroke, and an outline path with
        // fill none; none of them may be extruded.
        var custom = PresetGeometry.Create(PresetShape.EllipseRibbon).ToCustomGeometry(new Length(3_000_000), new Length(1_500_000));

        CollectionAssert.AreEqual(s_ribbonFills, custom.Paths.Select(static p => p.Fill).ToArray());
        CollectionAssert.AreEqual(s_ribbonStrokes, custom.Paths.Select(static p => p.Stroke).ToArray());
        CollectionAssert.AreEqual(s_ribbonExtrusions, custom.Paths.Select(static p => p.ExtrusionOk).ToArray());
    }

    // ------------------------------------------------------------------ literal values worked out by hand

    [TestMethod]
    public void RoundRectangle_ByDefault_HasTheLiteralsOfItsFormulas()
    {
        // roundRect at 1,000,000 x 500,000 EMU: ss = 500,000; x1 = ss * 16667 / 100000 = 83,335; il = x1 * 29289 / 100000.
        const double Kappa = 0.5522847498307936;
        const long X1 = 83_335;
        long il = (long)Math.Round(X1 * 29289 / 100000.0, MidpointRounding.AwayFromZero);

        var custom = PresetGeometry.Create(PresetShape.RoundRectangle).ToCustomGeometry(new Length(1_000_000), new Length(500_000));

        Assert.HasCount(1, custom.Paths);
        GeometryPath path = custom.Paths[0];
        Assert.AreEqual(1_000_000L, path.Width, "the roundRect path has no space of its own in the preset; the converted one has the shape size");
        Assert.AreEqual(500_000L, path.Height);
        Assert.AreEqual(PathFillMode.Normal, path.Fill);
        Assert.IsTrue(path.Stroke);

        // The top-left arc starts at (0, x1) and ends at (x1, 0); the cubic that stands for it has its control points at x1 (1 - k).
        long control = (long)Math.Round(X1 * (1.0 - Kappa), MidpointRounding.AwayFromZero);
        Assert.AreEqual(new MoveToCommand(Pt(0, X1)), path.Commands[0]);
        Assert.AreEqual(new CubicBezierToCommand(Pt(0, control), Pt(control, 0), Pt(X1, 0)), path.Commands[1]);
        Assert.AreEqual(new LineToCommand(Pt(1_000_000 - X1, 0)), path.Commands[2]);
        Assert.IsInstanceOfType<CloseCommand>(path.Commands[^1]);

        // The four sites: top, left, bottom and right middle, with the outward directions 270, 180, 90 and 0 degrees.
        long[] angles = [16_200_000, 10_800_000, 5_400_000, 0];
        (long X, long Y)[] positions = [(500_000, 0), (0, 250_000), (500_000, 500_000), (1_000_000, 250_000)];
        Assert.HasCount(4, custom.ConnectionSites);
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(new ConnectionSite(GeometryValue.Of(angles[i]), Pt(positions[i].X, positions[i].Y)), custom.ConnectionSites[i], $"site {i}");
        }

        Assert.AreEqual(new GeometryTextRect(GeometryValue.Of(il), GeometryValue.Of(il), GeometryValue.Of(1_000_000 - il), GeometryValue.Of(500_000 - il)), custom.TextRect);
    }

    [TestMethod]
    public void RoundRectangle_WithADeclaredAdjustValue_UsesIt()
    {
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 30_000);

        var custom = geometry.ToCustomGeometry(new Length(1_000_000), new Length(500_000));

        // x1 = 500,000 * 30,000 / 100,000 = 150,000.
        Assert.AreEqual(new MoveToCommand(Pt(0, 150_000)), custom.Paths[0].Commands[0]);
    }

    [TestMethod]
    public void AdjustValue_BeyondTheLimitsOfTheHandle_ConvertsWhatTheEvaluationDraws()
    {
        // The pin of the preset limits adj to 50,000: 90,000 draws as 50,000, a half circle at each end.
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 90_000);

        var custom = geometry.ToCustomGeometry(new Length(1_000_000), new Length(500_000));

        Assert.AreEqual(new MoveToCommand(Pt(0, 250_000)), custom.Paths[0].Commands[0]);
        AssertSameOutline(GeometryEvaluator.Evaluate(geometry, new Length(1_000_000), new Length(500_000)), GeometryEvaluator.Evaluate(custom, new Length(1_000_000), new Length(500_000)), "pinned", Tolerance);
    }

    [TestMethod]
    public void AdjustValues_TheGeometryDeclaresButThePresetDoesNotHave_AreIgnored()
    {
        var withUnknown = new PresetGeometry(PresetShape.RoundRectangle, [new GeometryGuide("noSuchValue", GuideFormula.Parse("val 5", "noSuchValue"))]);

        Assert.AreEqual(
            PresetGeometry.Create(PresetShape.RoundRectangle).ToCustomGeometry(new Length(1_000_000), new Length(500_000)),
            withUnknown.ToCustomGeometry(new Length(1_000_000), new Length(500_000)));
    }

    [TestMethod]
    public void Rectangle_WithNoHeight_HasAFlatPathWithNoVerticalSpace()
    {
        // rect: its coordinates are l, t, r, b; the width is the space across, and there is no height to scale from.
        var custom = PresetGeometry.Create(PresetShape.Rectangle).ToCustomGeometry(new Length(4_572_000), Length.Zero);

        GeometryPath path = custom.Paths.Single();
        Assert.AreEqual(4_572_000L, path.Width);
        Assert.AreEqual(0L, path.Height);
        CollectionAssert.AreEqual(
            new PathCommand[]
            {
                new MoveToCommand(Pt(0, 0)),
                new LineToCommand(Pt(4_572_000, 0)),
                new LineToCommand(Pt(4_572_000, 0)),
                new LineToCommand(Pt(0, 0)),
                new CloseCommand(),
            },
            path.Commands.ToArray());
        Assert.AreEqual(new GeometryTextRect(GeometryValue.Of(0), GeometryValue.Of(0), GeometryValue.Of(4_572_000), GeometryValue.Of(0)), custom.TextRect);
    }

    [TestMethod]
    public void UnknownPreset_ConvertsAsARectangle()
    {
        var unknown = new PresetGeometry(PresetShape.Unknown, [], "notAShape");

        Assert.AreEqual(
            PresetGeometry.Create(PresetShape.Rectangle).ToCustomGeometry(new Length(1_000), new Length(500)),
            unknown.ToCustomGeometry(new Length(1_000), new Length(500)));
    }

    [TestMethod]
    public void SitesAndTextRect_FollowTheDefinitionOfEveryPreset()
    {
        Assert.HasCount(4, PresetGeometry.Create(PresetShape.Rectangle).ToCustomGeometry(new Length(1_000), new Length(500)).ConnectionSites, "rect has four sites");
        foreach (PresetShape preset in Presets())
        {
            var converted = PresetGeometry.Create(preset).ToCustomGeometry(new Length(1_000), new Length(500));
            Assert.HasCount(GeometryBody.ForPreset(preset).Sites.Length, converted.ConnectionSites, preset.ToString());
            Assert.AreEqual(GeometryBody.ForPreset(preset).TextRect is not null, converted.TextRect is not null, preset.ToString());
        }
    }

    // ------------------------------------------------------------------ arguments

    [TestMethod]
    public void ASizeBelowZeroOrBeyondWhatALiteralHolds_Throws()
    {
        var geometry = PresetGeometry.Create(PresetShape.RoundRectangle);

        Assert.Throws<ArgumentOutOfRangeException>(() => geometry.ToCustomGeometry(new Length(-1), new Length(10)));
        Assert.Throws<ArgumentOutOfRangeException>(() => geometry.ToCustomGeometry(new Length(10), new Length(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => geometry.ToCustomGeometry(new Length(GeometryValue.MaxLiteralMagnitude + 1), new Length(10)));
        Assert.Throws<ArgumentOutOfRangeException>(() => geometry.ToCustomGeometry(new Length(10), new Length(GeometryValue.MaxLiteralMagnitude + 1)));
        Assert.IsNotNull(geometry.ToCustomGeometry(new Length(GeometryValue.MaxLiteralMagnitude), Length.Zero));
    }

    [TestMethod]
    public void TheResult_IsDeterministic()
    {
        var geometry = PresetGeometry.Create(PresetShape.CircularArrow);

        var first = geometry.ToCustomGeometry(new Length(3_000_000), new Length(2_000_000));
        var second = geometry.ToCustomGeometry(new Length(3_000_000), new Length(2_000_000));

        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
    }

    private static GeometryPoint Pt(long x, long y)
    {
        return new GeometryPoint(GeometryValue.Of(x), GeometryValue.Of(y));
    }
}
