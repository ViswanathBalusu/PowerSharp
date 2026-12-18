// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// <see cref="CustomGeometryBuilder"/> (T09.04.04, IR-SHP-008, FR-SHP-162, FR-SHP-163, FR-SHP-167): a star, a rounded tab and an open
/// polyline are built and evaluated, and the evaluated segments and sites are compared with values worked out by hand; the path
/// size, the PowerPoint form of the result, the state rules and each rejection with the path and command index are checked.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SHP-008")]
[Requirement("FR-SHP-162")]
[Requirement("FR-SHP-163")]
[Requirement("FR-SHP-167")]
public sealed class CustomGeometryBuilderTests
{
    // The control distance of a quarter-circle arc as a fraction of the radius: 4/3 * tan(90 degrees / 4).
    private const double Kappa = 0.5522847498307936;

    private static Length L(long emu)
    {
        return new Length(emu);
    }

    private static Angle Deg(int degrees)
    {
        return new Angle(degrees * Angle.UnitsPerDegree);
    }

    private static GeometryValue Lit(long value)
    {
        return GeometryValue.Of(value);
    }

    private static GeometryPoint Pt(long x, long y)
    {
        return new GeometryPoint(GeometryValue.Of(x), GeometryValue.Of(y));
    }

    // Custom geometry has no public evaluation yet (T09.04.06), so the literal values of the built geometry are compiled by hand into
    // the body the evaluator runs on, and evaluated with the same path, site and text rectangle code as the presets.
    private static EvaluatedGeometry Evaluate(CustomGeometry geometry, double width, double height)
    {
        static GuideOperand Operand(GeometryValue value)
        {
            Assert.IsTrue(value.IsLiteral, "the builder writes literals only");
            return GuideOperand.Of(value.Literal);
        }

        static IEnumerable<GeometryValue> Values(PathCommand command)
        {
            return command switch
            {
                MoveToCommand move => [move.Point.X, move.Point.Y],
                LineToCommand line => [line.Point.X, line.Point.Y],
                ArcToCommand arc => [arc.WidthRadius, arc.HeightRadius, arc.StartAngle, arc.SwingAngle],
                QuadraticBezierToCommand quad => [quad.Control.X, quad.Control.Y, quad.End.X, quad.End.Y],
                CubicBezierToCommand cubic => [cubic.Control1.X, cubic.Control1.Y, cubic.Control2.X, cubic.Control2.Y, cubic.End.X, cubic.End.Y],
                _ => [],
            };
        }

        static PathCommandKind Kind(PathCommand command)
        {
            return command switch
            {
                MoveToCommand => PathCommandKind.MoveTo,
                LineToCommand => PathCommandKind.LineTo,
                ArcToCommand => PathCommandKind.ArcTo,
                QuadraticBezierToCommand => PathCommandKind.QuadraticBezierTo,
                CubicBezierToCommand => PathCommandKind.CubicBezierTo,
                _ => PathCommandKind.Close,
            };
        }

        CompiledPath[] paths =
        [
            .. geometry.Paths.Select(static path => new CompiledPath(
                path.Width,
                path.Height,
                path.Fill,
                path.Stroke,
                path.ExtrusionOk,
                [.. path.Commands.Select(Kind)],
                [.. path.Commands.SelectMany(Values).Select(Operand)])),
        ];
        CompiledSite[] sites = [.. geometry.ConnectionSites.Select(static site => new CompiledSite(Operand(site.Angle), Operand(site.Position.X), Operand(site.Position.Y)))];
        GuideOperand[]? textRect = geometry.TextRect is { } rect ? [Operand(rect.Left), Operand(rect.Top), Operand(rect.Right), Operand(rect.Bottom)] : null;
        var body = GeometryBody.Create([], sites, textRect, paths);
        return GeometryEvaluator.EvaluateDefinition(GuideProgram.Compile([], []), body, width, height, null, default);
    }
    private static void AssertSegment(EvaluatedSegment actual, SegmentKind kind, params double[] coordinates)
    {
        Assert.AreEqual(kind, actual.Kind);
        double[] actualCoordinates = [actual.X1, actual.Y1, actual.X2, actual.Y2, actual.X3, actual.Y3];
        for (int i = 0; i < actualCoordinates.Length; i++)
        {
            double expected = i < coordinates.Length ? coordinates[i] : 0.0;
            Assert.AreEqual(expected, actualCoordinates[i], 1e-6, $"{kind} coordinate {i}");
        }
    }

    private static void AssertProblem(CustomGeometryBuilder builder, params string[] fragments)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => builder.Build());
        foreach (string fragment in fragments)
        {
            StringAssert.Contains(error.Message, fragment);
        }
    }

    // ---- The three shapes of the task ----

    [TestMethod]
    public void A_star_in_a_path_space_is_scaled_to_the_shape()
    {
        // Ten vertices on two circles around (50000, 50000) in a 100000 x 100000 path space: radius 50000 and 20000, every 36 degrees,
        // starting at the top. The coordinates are the rounded values of the circle points.
        var vertices = new List<(long X, long Y)>();
        for (int i = 0; i < 10; i++)
        {
            double radius = i % 2 == 0 ? 50_000.0 : 20_000.0;
            double angle = (-90.0 + (36.0 * i)) * Math.PI / 180.0;
            vertices.Add((50_000 + (long)Math.Round(radius * Math.Cos(angle)), 50_000 + (long)Math.Round(radius * Math.Sin(angle))));
        }

        CustomGeometryBuilder builder = CustomGeometry.CreateBuilder().BeginPath(L(100_000), L(100_000)).MoveTo(L(vertices[0].X), L(vertices[0].Y));
        for (int i = 1; i < vertices.Count; i++)
        {
            builder.LineTo(L(vertices[i].X), L(vertices[i].Y));
        }

        CustomGeometry star = builder
            .Close()
            .EndPath()
            .AddConnectionSite(L(150_000), L(0), Deg(270))
            .AddConnectionSite(L(300_000), L(100_000), Deg(0))
            .SetTextRect(L(75_000), L(50_000), L(225_000), L(150_000))
            .Build();

        Assert.HasCount(1, star.Paths);
        Assert.AreEqual(100_000, star.Paths[0].Width, "w is set when a path size is given (FR-SHP-163)");
        Assert.AreEqual(100_000, star.Paths[0].Height);
        Assert.AreEqual(11, star.Paths[0].Commands.Count);
        Assert.AreEqual(new MoveToCommand(Pt(50_000, 0)), star.Paths[0].Commands[0], "the top vertex is the first point");

        // A 300000 x 200000 shape scales x by 3 and y by 2.
        EvaluatedGeometry evaluated = Evaluate(star, 300_000, 200_000);
        IReadOnlyList<EvaluatedSegment> segments = evaluated.Paths[0].Segments;
        Assert.HasCount(11, segments);
        AssertSegment(segments[0], SegmentKind.MoveTo, vertices[0].X * 3.0, vertices[0].Y * 2.0);
        for (int i = 1; i < 10; i++)
        {
            AssertSegment(segments[i], SegmentKind.LineTo, vertices[i].X * 3.0, vertices[i].Y * 2.0);
        }

        AssertSegment(segments[10], SegmentKind.Close);
        Assert.AreEqual(PathFillMode.Normal, evaluated.Paths[0].Fill);
        Assert.IsTrue(evaluated.Paths[0].Stroke);

        // Sites and the text rectangle are in shape EMU: they are not scaled by the path size.
        Assert.HasCount(2, evaluated.ConnectionSites);
        Assert.AreEqual(150_000, evaluated.ConnectionSites[0].X, 0.0);
        Assert.AreEqual(0, evaluated.ConnectionSites[0].Y, 0.0);
        Assert.AreEqual(3 * Math.PI / 2, evaluated.ConnectionSites[0].Direction, 1e-9, "270 degrees points up");
        Assert.AreEqual(300_000, evaluated.ConnectionSites[1].X, 0.0);
        Assert.AreEqual(100_000, evaluated.ConnectionSites[1].Y, 0.0);
        Assert.AreEqual(0.0, evaluated.ConnectionSites[1].Direction, 0.0);
        Assert.AreEqual(new EvaluatedRect(75_000, 50_000, 225_000, 150_000), evaluated.TextRect);
    }

    [TestMethod]
    public void A_rounded_tab_has_arcs_that_become_quarter_circle_curves()
    {
        // A 1000 x 600 path space with two corners of radius 100 on top. Each arc is a quarter circle, so one cubic Bezier with
        // control points at kappa times the radius from the end points. The shape is twice the size: every number doubles.
        CustomGeometry tab = CustomGeometry.CreateBuilder()
            .BeginPath(L(1000), L(600))
            .MoveTo(L(0), L(100))
            .ArcTo(L(100), L(100), Deg(180), Deg(90))
            .LineTo(L(900), L(0))
            .ArcTo(L(100), L(100), Deg(270), Deg(90))
            .LineTo(L(1000), L(600))
            .LineTo(L(0), L(600))
            .Close()
            .EndPath()
            .Build();

        Assert.AreEqual(
            new ArcToCommand(Lit(100), Lit(100), Lit(10_800_000), Lit(5_400_000)),
            tab.Paths[0].Commands[1],
            "angles are written in 60,000ths of a degree");

        IReadOnlyList<EvaluatedSegment> segments = Evaluate(tab, 2000, 1200).Paths[0].Segments;

        Assert.HasCount(7, segments);
        AssertSegment(segments[0], SegmentKind.MoveTo, 0, 200);
        AssertSegment(segments[1], SegmentKind.CubicTo, 0, 200 - (200 * Kappa), 200 - (200 * Kappa), 0, 200, 0);
        AssertSegment(segments[2], SegmentKind.LineTo, 1800, 0);
        AssertSegment(segments[3], SegmentKind.CubicTo, 1800 + (200 * Kappa), 0, 2000, 200 - (200 * Kappa), 2000, 200);
        AssertSegment(segments[4], SegmentKind.LineTo, 2000, 1200);
        AssertSegment(segments[5], SegmentKind.LineTo, 0, 1200);
        AssertSegment(segments[6], SegmentKind.Close);
    }

    [TestMethod]
    public void An_open_polyline_without_a_path_size_uses_shape_units_and_is_not_filled()
    {
        CustomGeometry polyline = CustomGeometry.CreateBuilder()
            .BeginPath(fill: PathFillMode.None)
            .MoveTo(L(0), L(0))
            .LineTo(L(100), L(200))
            .LineTo(L(300), L(100))
            .LineTo(L(500), L(300))
            .Build();

        Assert.AreEqual(0, polyline.Paths[0].Width, "no path size: w stays 0");
        Assert.AreEqual(0, polyline.Paths[0].Height);

        EvaluatedGeometry evaluated = Evaluate(polyline, 500, 300);
        EvaluatedPath path = evaluated.Paths[0];
        Assert.AreEqual(PathFillMode.None, path.Fill);
        Assert.IsTrue(path.Stroke);
        Assert.HasCount(4, path.Segments);
        AssertSegment(path.Segments[0], SegmentKind.MoveTo, 0, 0);
        AssertSegment(path.Segments[1], SegmentKind.LineTo, 100, 200);
        AssertSegment(path.Segments[2], SegmentKind.LineTo, 300, 100);
        AssertSegment(path.Segments[3], SegmentKind.LineTo, 500, 300);

        Assert.IsEmpty(evaluated.ConnectionSites, "geometry without connection sites behaves as having none (FR-SHP-167)");
        Assert.AreEqual(new EvaluatedRect(0, 0, 500, 300), evaluated.TextRect, "no text rectangle: the whole shape");
    }

    // ---- Result form ----

    [TestMethod]
    public void Built_geometry_is_in_the_PowerPoint_form_with_literal_values()
    {
        CustomGeometry geometry = CustomGeometry.CreateBuilder()
            .BeginPath(L(10), L(20), PathFillMode.Darken, stroke: false)
            .MoveTo(L(1), L(2))
            .QuadraticBezierTo(L(3), L(4), L(5), L(6))
            .CubicBezierTo(L(7), L(8), L(9), L(10), L(11), L(12))
            .AddConnectionSite(L(13), L(14), new Angle(-5_400_000))
            .Build();

        Assert.IsEmpty(geometry.AdjustValues);
        Assert.IsEmpty(geometry.Guides);
        Assert.IsEmpty(geometry.Handles);
        Assert.IsNull(geometry.TextRect);
        Assert.AreEqual(new ConnectionSite(Lit(-5_400_000), Pt(13, 14)), geometry.ConnectionSites.Single());

        var expected = new CustomGeometry(
            [],
            [],
            [],
            [new ConnectionSite(Lit(-5_400_000), Pt(13, 14))],
            null,
            [
                new GeometryPath(
                    10,
                    20,
                    PathFillMode.Darken,
                    false,
                    true,
                    [
                        new MoveToCommand(Pt(1, 2)),
                        new QuadraticBezierToCommand(Pt(3, 4), Pt(5, 6)),
                        new CubicBezierToCommand(Pt(7, 8), Pt(9, 10), Pt(11, 12)),
                    ]),
            ]);
        Assert.AreEqual(expected, geometry);
        Assert.IsTrue(geometry.Paths[0].Commands.All(static command => command switch
        {
            MoveToCommand move => move.Point.X.IsLiteral && move.Point.Y.IsLiteral,
            QuadraticBezierToCommand quad => quad.Control.X.IsLiteral && quad.End.Y.IsLiteral,
            CubicBezierToCommand cubic => cubic.Control1.X.IsLiteral && cubic.Control2.Y.IsLiteral && cubic.End.X.IsLiteral,
            _ => false,
        }));
    }

    [TestMethod]
    public void Paths_are_kept_in_the_order_they_are_begun_and_BeginPath_ends_the_open_path()
    {
        CustomGeometry geometry = CustomGeometry.CreateBuilder()
            .BeginPath()
            .MoveTo(L(0), L(0))
            .LineTo(L(10), L(0))
            .BeginPath(L(5), L(5), PathFillMode.Lighten)
            .MoveTo(L(1), L(1))
            .Close()
            .EndPath()
            .BeginPath()
            .MoveTo(L(2), L(2))
            .Build();

        Assert.HasCount(3, geometry.Paths);
        Assert.AreEqual(2, geometry.Paths[0].Commands.Count);
        Assert.AreEqual(PathFillMode.Normal, geometry.Paths[0].Fill);
        Assert.AreEqual(5, geometry.Paths[1].Width);
        Assert.AreEqual(PathFillMode.Lighten, geometry.Paths[1].Fill);
        Assert.AreEqual(new MoveToCommand(Pt(2, 2)), geometry.Paths[2].Commands.Single(), "Build includes the open path");
    }

    [TestMethod]
    public void The_builder_can_go_on_after_Build_and_built_geometry_does_not_change()
    {
        CustomGeometryBuilder builder = CustomGeometry.CreateBuilder().BeginPath().MoveTo(L(0), L(0)).LineTo(L(1), L(1));
        CustomGeometry first = builder.Build();
        CustomGeometry again = builder.Build();
        Assert.AreEqual(first, again);
        Assert.AreNotSame(first, again);

        CustomGeometry second = builder.LineTo(L(2), L(2)).AddConnectionSite(L(0), L(0), Angle.Zero).Build();

        Assert.AreEqual(2, first.Paths[0].Commands.Count);
        Assert.IsEmpty(first.ConnectionSites);
        Assert.AreEqual(3, second.Paths[0].Commands.Count);
        Assert.HasCount(1, second.ConnectionSites);
    }

    [TestMethod]
    public void A_later_text_rectangle_replaces_an_earlier_one()
    {
        CustomGeometry geometry = CustomGeometry.CreateBuilder()
            .SetTextRect(L(1), L(2), L(3), L(4))
            .SetTextRect(L(5), L(6), L(7), L(8))
            .Build();

        Assert.AreEqual(new GeometryTextRect(Lit(5), Lit(6), Lit(7), Lit(8)), geometry.TextRect);
        Assert.IsEmpty(geometry.Paths);
    }

    // ---- State rules ----

    [TestMethod]
    public void A_drawing_method_without_an_open_path_is_an_invalid_operation()
    {
        Assert.Throws<InvalidOperationException>(() => CustomGeometry.CreateBuilder().MoveTo(L(0), L(0)));
        Assert.Throws<InvalidOperationException>(() => CustomGeometry.CreateBuilder().LineTo(L(0), L(0)));
        Assert.Throws<InvalidOperationException>(() => CustomGeometry.CreateBuilder().ArcTo(L(1), L(1), Angle.Zero, Angle.Quarter));
        Assert.Throws<InvalidOperationException>(() => CustomGeometry.CreateBuilder().QuadraticBezierTo(L(0), L(0), L(1), L(1)));
        Assert.Throws<InvalidOperationException>(() => CustomGeometry.CreateBuilder().CubicBezierTo(L(0), L(0), L(1), L(1), L(2), L(2)));
        Assert.Throws<InvalidOperationException>(() => CustomGeometry.CreateBuilder().Close());
        Assert.Throws<InvalidOperationException>(() => CustomGeometry.CreateBuilder().EndPath());
        Assert.Throws<InvalidOperationException>(() => CustomGeometry.CreateBuilder().BeginPath().EndPath().LineTo(L(0), L(0)));
        Assert.Throws<InvalidOperationException>(() => CustomGeometry.CreateBuilder().BeginPath().EndPath().EndPath());
    }

    [TestMethod]
    public void A_path_size_needs_both_the_width_and_the_height()
    {
        Assert.Throws<ArgumentException>(() => CustomGeometry.CreateBuilder().BeginPath(width: L(10)));
        Assert.Throws<ArgumentException>(() => CustomGeometry.CreateBuilder().BeginPath(height: L(10)));
    }

    [TestMethod]
    public void Each_call_of_CreateBuilder_returns_a_new_builder()
    {
        Assert.AreNotSame(CustomGeometry.CreateBuilder(), CustomGeometry.CreateBuilder());
        CustomGeometry empty = CustomGeometry.CreateBuilder().Build();
        Assert.IsEmpty(empty.Paths);
    }

    // ---- Rejection by Build, with the path and the command index ----

    [TestMethod]
    public void A_negative_path_extent_is_rejected_with_the_path_index()
    {
        CustomGeometryBuilder builder = CustomGeometry.CreateBuilder()
            .BeginPath().MoveTo(L(0), L(0))
            .BeginPath(L(-1), L(5)).MoveTo(L(0), L(0));
        AssertProblem(builder, "Path 1", "negative");

        AssertProblem(CustomGeometry.CreateBuilder().BeginPath(L(5), L(-5)), "Path 0", "negative");
    }

    [TestMethod]
    public void A_drawing_command_before_the_first_moveTo_is_rejected_with_the_command_index()
    {
        CustomGeometryBuilder builder = CustomGeometry.CreateBuilder()
            .BeginPath().MoveTo(L(0), L(0)).LineTo(L(1), L(1)).EndPath()
            .BeginPath().LineTo(L(1), L(1));
        AssertProblem(builder, "Path 1, command 0 (lnTo)", "moveTo");

        AssertProblem(CustomGeometry.CreateBuilder().BeginPath().Close(), "Path 0, command 0 (close)");
        AssertProblem(
            CustomGeometry.CreateBuilder().BeginPath().ArcTo(L(1), L(1), Angle.Zero, Angle.Quarter),
            "Path 0, command 0 (arcTo)");
    }

    [TestMethod]
    public void A_value_the_file_format_cannot_hold_is_rejected_with_the_command_index()
    {
        long beyond = (1L << 40) + 1;
        AssertProblem(
            CustomGeometry.CreateBuilder().BeginPath().MoveTo(L(0), L(0)).LineTo(L(10), L(10)).CubicBezierTo(L(0), L(0), L(beyond), L(0), L(1), L(1)),
            "Path 0, command 2 (cubicBezTo)",
            "second control point");

        AssertProblem(
            CustomGeometry.CreateBuilder().BeginPath().MoveTo(L(0), L(0)).LineTo(L(beyond), L(0)),
            "Path 0, command 1 (lnTo)");

        AssertProblem(CustomGeometry.CreateBuilder().AddConnectionSite(L(beyond), L(0), Angle.Zero), "Connection site 0");
        AssertProblem(CustomGeometry.CreateBuilder().SetTextRect(L(0), L(0), L(beyond), L(0)), "Text rectangle right");
    }

    [TestMethod]
    public void The_extent_of_a_path_space_at_the_limit_is_accepted_and_beyond_it_is_rejected()
    {
        CustomGeometryBuilder ok = CustomGeometry.CreateBuilder().BeginPath(L(27_273_042_316_900), L(1)).MoveTo(L(0), L(0));
        Assert.AreEqual(27_273_042_316_900, ok.Build().Paths[0].Width);

        AssertProblem(CustomGeometry.CreateBuilder().BeginPath(L(27_273_042_316_901), L(1)), "Path 0", "extent");
    }
}
