// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// The custom geometry records of spec 09 section 3.5 (T09.04.01, FR-SHP-160, FR-SHP-162): value equality of every record and
/// list, immutability and sharing, and each validation failure with the path and command index in its message.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-160")]
[Requirement("FR-SHP-162")]
public sealed class CustomGeometryModelTests
{
    private const long Limit = 1L << 40;

    // ---- Fixtures ----

    private static GeometryValue Lit(long value)
    {
        return GeometryValue.Of(value);
    }

    private static GeometryPoint Pt(long x, long y)
    {
        return new GeometryPoint(GeometryValue.Of(x), GeometryValue.Of(y));
    }

    private static GeometryGuide Gd(string name, string formula)
    {
        return new GeometryGuide(name, GuideFormula.Parse(formula, name));
    }

    // A triangle with a guide-bound point, an arc and a close, plus every other command, in a 100 x 100 space.
    private static GeometryPath SamplePath()
    {
        return new GeometryPath(
            100,
            100,
            PathFillMode.Normal,
            true,
            true,
            [
                new MoveToCommand(Pt(0, 100)),
                new LineToCommand(new GeometryPoint(GeometryValue.Guide("x1"), Lit(0))),
                new ArcToCommand(Lit(10), Lit(20), Lit(0), Lit(5_400_000)),
                new QuadraticBezierToCommand(Pt(50, 50), Pt(60, 60)),
                new CubicBezierToCommand(Pt(1, 2), Pt(3, 4), Pt(5, 6)),
                new CloseCommand(),
            ]);
    }

    private static CustomGeometry Sample()
    {
        return new CustomGeometry(
            [Gd("adj", "val 25000")],
            [Gd("x1", "*/ w adj 100000")],
            [new XYHandle(Pt(10, 20), "adj", Lit(0), Lit(50_000), null, null, null)],
            [new ConnectionSite(Lit(16_200_000), Pt(50, 0))],
            new GeometryTextRect(Lit(0), Lit(0), GeometryValue.Guide("r"), GeometryValue.Guide("b")),
            [SamplePath()]);
    }

    private static CustomGeometry WithPath(params PathCommand[] commands)
    {
        return new CustomGeometry([], [], [], [], null, [new GeometryPath(0, 0, PathFillMode.Normal, true, true, commands)]);
    }

    private static string Problem(CustomGeometry geometry)
    {
        Assert.IsFalse(geometry.TryValidate(out string? problem));
        Assert.IsNotNull(problem);
        ArgumentException error = Assert.Throws<ArgumentException>(geometry.Validate);
        Assert.AreEqual(problem, error.Message, "Validate throws what TryValidate reports");
        return problem;
    }

    private static void IsProblem(CustomGeometry geometry, params string[] fragments)
    {
        string problem = Problem(geometry);
        foreach (string fragment in fragments)
        {
            StringAssert.Contains(problem, fragment);
        }
    }

    // ---- Value equality ----

    [TestMethod]
    public void Geometry_built_twice_is_equal_with_the_same_hash_code()
    {
        CustomGeometry first = Sample();
        CustomGeometry second = Sample();

        Assert.AreNotSame(first, second);
        Assert.AreEqual(first, second);
        Assert.IsTrue(first == second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreEqual(first.Paths[0], second.Paths[0]);
        Assert.AreEqual(first.Paths[0].GetHashCode(), second.Paths[0].GetHashCode());
        Assert.AreEqual(first.Handles[0], second.Handles[0]);
        Assert.AreEqual(first.TextRect, second.TextRect);
    }

    [TestMethod]
    public void A_change_of_any_member_makes_geometry_unequal()
    {
        CustomGeometry baseline = Sample();
        CustomGeometry[] changed =
        [
            baseline with { AdjustValues = [Gd("adj", "val 25001")] },
            baseline with { AdjustValues = [Gd("adj2", "val 25000")] },
            baseline with { Guides = [Gd("x1", "*/ w adj 100001")] },
            baseline with { Guides = [] },
            baseline with { Handles = [] },
            baseline with { ConnectionSites = [new ConnectionSite(Lit(16_200_001), Pt(50, 0))] },
            baseline with { TextRect = null },
            baseline with { TextRect = new GeometryTextRect(Lit(0), Lit(0), GeometryValue.Guide("r"), GeometryValue.Guide("t")) },
            baseline with { Paths = [] },
            baseline with { Paths = [SamplePath(), SamplePath()] },
        ];

        foreach (CustomGeometry other in changed)
        {
            Assert.AreNotEqual(baseline, other);
            Assert.IsTrue(baseline != other);
        }
    }

    [TestMethod]
    public void Lists_compare_by_element_and_order()
    {
        var a = new CustomGeometry([], [Gd("a", "val 1"), Gd("b", "val 2")], [], [], null, []);
        var same = new CustomGeometry([], [Gd("a", "val 1"), Gd("b", "val 2")], [], [], null, []);
        var swapped = new CustomGeometry([], [Gd("b", "val 2"), Gd("a", "val 1")], [], [], null, []);

        Assert.AreEqual(a, same);
        Assert.AreEqual(a.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(a, swapped);
    }

    [TestMethod]
    public void Every_path_member_takes_part_in_equality()
    {
        GeometryPath baseline = SamplePath();
        GeometryPath[] changed =
        [
            baseline with { Width = 101 },
            baseline with { Height = 99 },
            baseline with { Fill = PathFillMode.Darken },
            baseline with { Stroke = false },
            baseline with { ExtrusionOk = false },
            baseline with { Commands = [new MoveToCommand(Pt(0, 100))] },
        ];

        Assert.AreEqual(baseline, SamplePath());
        foreach (GeometryPath other in changed)
        {
            Assert.AreNotEqual(baseline, other);
        }
    }

    [TestMethod]
    public void Commands_compare_by_kind_and_value()
    {
        Assert.AreEqual(new MoveToCommand(Pt(1, 2)), new MoveToCommand(Pt(1, 2)));
        Assert.AreNotEqual(new MoveToCommand(Pt(1, 2)), new MoveToCommand(Pt(1, 3)));
        Assert.AreNotEqual<PathCommand>(new MoveToCommand(Pt(1, 2)), new LineToCommand(Pt(1, 2)));
        Assert.AreEqual(new CloseCommand(), new CloseCommand());
        Assert.AreEqual(new CloseCommand().GetHashCode(), new CloseCommand().GetHashCode());
        Assert.AreEqual(new ArcToCommand(Lit(1), Lit(2), Lit(3), Lit(4)), new ArcToCommand(Lit(1), Lit(2), Lit(3), Lit(4)));
        Assert.AreNotEqual(new ArcToCommand(Lit(1), Lit(2), Lit(3), Lit(4)), new ArcToCommand(Lit(1), Lit(2), Lit(4), Lit(3)));
        Assert.AreEqual(new QuadraticBezierToCommand(Pt(1, 2), Pt(3, 4)), new QuadraticBezierToCommand(Pt(1, 2), Pt(3, 4)));
        Assert.AreNotEqual(new QuadraticBezierToCommand(Pt(1, 2), Pt(3, 4)), new QuadraticBezierToCommand(Pt(3, 4), Pt(1, 2)));
        Assert.AreEqual(new CubicBezierToCommand(Pt(1, 2), Pt(3, 4), Pt(5, 6)), new CubicBezierToCommand(Pt(1, 2), Pt(3, 4), Pt(5, 6)));
        Assert.AreNotEqual(new CubicBezierToCommand(Pt(1, 2), Pt(3, 4), Pt(5, 6)), new CubicBezierToCommand(Pt(1, 2), Pt(3, 4), Pt(5, 7)));
    }

    [TestMethod]
    public void A_literal_and_a_guide_reference_are_different_coordinates()
    {
        Assert.AreNotEqual(new LineToCommand(new GeometryPoint(Lit(0), Lit(0))), new LineToCommand(new GeometryPoint(GeometryValue.Guide("t"), Lit(0))));
        Assert.AreEqual(new LineToCommand(new GeometryPoint(GeometryValue.Guide("t"), Lit(0))), new LineToCommand(new GeometryPoint(GeometryValue.Guide("t"), Lit(0))));
        Assert.AreNotEqual(new LineToCommand(new GeometryPoint(GeometryValue.Guide("t"), Lit(0))), new LineToCommand(new GeometryPoint(GeometryValue.Guide("T"), Lit(0))));
    }

    [TestMethod]
    public void Handles_compare_by_kind_and_every_member()
    {
        var xy = new XYHandle(Pt(1, 2), "a", Lit(0), Lit(10), "b", Lit(1), Lit(11));
        var polar = new PolarHandle(Pt(1, 2), "a", Lit(0), Lit(10), "b", Lit(1), Lit(11));

        Assert.AreEqual(xy, new XYHandle(Pt(1, 2), "a", Lit(0), Lit(10), "b", Lit(1), Lit(11)));
        Assert.AreEqual(polar, new PolarHandle(Pt(1, 2), "a", Lit(0), Lit(10), "b", Lit(1), Lit(11)));
        Assert.AreNotEqual<AdjustHandle>(xy, polar);
        Assert.AreNotEqual(xy, xy with { Position = Pt(1, 3) });
        Assert.AreNotEqual(xy, xy with { GuideX = "c" });
        Assert.AreNotEqual(xy, xy with { MinX = null });
        Assert.AreNotEqual(xy, xy with { MaxY = Lit(12) });
        Assert.AreNotEqual(polar, polar with { GuideAngle = null });
        Assert.AreNotEqual(polar, polar with { MaxAngle = Lit(21_600_000) });
        Assert.AreEqual(Pt(1, 2), xy.Position);
        Assert.AreEqual(Pt(1, 2), ((AdjustHandle)polar).Position);
    }

    [TestMethod]
    public void Connection_sites_and_text_rectangles_compare_by_value()
    {
        var site = new ConnectionSite(Lit(0), Pt(1, 2));

        Assert.AreEqual(site, new ConnectionSite(Lit(0), Pt(1, 2)));
        Assert.AreNotEqual(site, new ConnectionSite(Lit(1), Pt(1, 2)));
        Assert.AreNotEqual(site, new ConnectionSite(Lit(0), Pt(2, 2)));
        Assert.AreEqual(new GeometryTextRect(Lit(1), Lit(2), Lit(3), Lit(4)), new GeometryTextRect(Lit(1), Lit(2), Lit(3), Lit(4)));
        Assert.AreNotEqual(new GeometryTextRect(Lit(1), Lit(2), Lit(3), Lit(4)), new GeometryTextRect(Lit(1), Lit(2), Lit(3), Lit(5)));
        Assert.AreEqual(default(GeometryPoint), Pt(0, 0));
    }

    // ---- Immutability and sharing ----

    [TestMethod]
    public void Changing_the_source_lists_does_not_change_the_geometry()
    {
        var guides = new List<GeometryGuide> { Gd("a", "val 1") };
        var paths = new List<GeometryPath> { SamplePath() };
        var commands = new List<PathCommand> { new MoveToCommand(Pt(0, 0)) };
        var geometry = new CustomGeometry([], guides, [], [], null, paths);
        var path = new GeometryPath(0, 0, PathFillMode.Normal, true, true, commands);

        guides.Add(Gd("b", "val 2"));
        paths.Clear();
        commands.Add(new CloseCommand());

        Assert.AreEqual(1, geometry.Guides.Count);
        Assert.AreEqual(1, geometry.Paths.Count);
        Assert.AreEqual(1, path.Commands.Count);
    }

    [TestMethod]
    public void The_exposed_lists_cannot_be_changed()
    {
        CustomGeometry geometry = Sample();

        Assert.Throws<NotSupportedException>(() => ((IList<GeometryGuide>)geometry.Guides).Add(Gd("z", "val 0")));
        Assert.Throws<NotSupportedException>(() => ((IList<GeometryPath>)geometry.Paths).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<PathCommand>)geometry.Paths[0].Commands).RemoveAt(0));
        Assert.Throws<NotSupportedException>(() => ((IList<AdjustHandle>)geometry.Handles).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<ConnectionSite>)geometry.ConnectionSites).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<GeometryGuide>)geometry.AdjustValues).Clear());
    }

    [TestMethod]
    public void One_geometry_can_be_shared_between_shapes_and_a_copy_leaves_it_untouched()
    {
        CustomGeometry shared = Sample();
        ShapeGeometry[] shapeGeometries = [shared, shared];

        CustomGeometry edited = shared with { Paths = [] };

        Assert.AreSame(shapeGeometries[0], shapeGeometries[1]);
        Assert.AreEqual(Sample(), shapeGeometries[0]);
        Assert.AreEqual(1, shared.Paths.Count);
        Assert.AreEqual(0, edited.Paths.Count);
        Assert.AreSame(shared.Guides, edited.Guides, "the unchanged lists are shared, not copied again");
        Assert.AreNotEqual(shapeGeometries[0], edited);
    }

    [TestMethod]
    public void Custom_and_preset_geometry_are_never_equal()
    {
        ShapeGeometry custom = new CustomGeometry([], [], [], [], null, []);
        ShapeGeometry preset = PresetGeometry.Create(PresetShape.Rectangle);

        Assert.AreNotEqual(custom, preset);
        Assert.AreNotEqual(preset, custom);
        Assert.AreEqual(custom, new CustomGeometry([], [], [], [], null, []));
    }

    [TestMethod]
    public void Null_lists_are_rejected_at_construction_and_in_with_expressions()
    {
        CustomGeometry geometry = Sample();

        Assert.Throws<ArgumentNullException>(() => new CustomGeometry(null!, [], [], [], null, []));
        Assert.Throws<ArgumentNullException>(() => new CustomGeometry([], null!, [], [], null, []));
        Assert.Throws<ArgumentNullException>(() => new CustomGeometry([], [], null!, [], null, []));
        Assert.Throws<ArgumentNullException>(() => new CustomGeometry([], [], [], null!, null, []));
        Assert.Throws<ArgumentNullException>(() => new CustomGeometry([], [], [], [], null, null!));
        Assert.Throws<ArgumentNullException>(() => new GeometryPath(0, 0, PathFillMode.Normal, true, true, null!));
        Assert.Throws<ArgumentNullException>(() => geometry with { Paths = null! });
        Assert.Throws<ArgumentNullException>(() => SamplePath() with { Commands = null! });
    }

    // ---- Validation: valid geometry ----

    [TestMethod]
    public void Geometry_with_every_command_kind_is_valid()
    {
        CustomGeometry geometry = Sample();

        geometry.Validate();
        Assert.IsTrue(geometry.TryValidate(out string? problem));
        Assert.IsNull(problem);
    }

    [TestMethod]
    public void Empty_geometry_and_paths_without_commands_are_valid()
    {
        new CustomGeometry([], [], [], [], null, []).Validate();
        WithPath().Validate();
    }

    [TestMethod]
    public void Literals_at_the_limit_and_unresolved_guide_names_are_valid()
    {
        WithPath(
            new MoveToCommand(Pt(Limit, -Limit)),
            new LineToCommand(new GeometryPoint(GeometryValue.Guide("nothingLikeThis"), Lit(0))),
            new CloseCommand(),
            new CloseCommand(),
            new LineToCommand(Pt(1, 1)),
            new MoveToCommand(Pt(0, 0)),
            new LineToCommand(Pt(2, 2))).Validate();
        new CustomGeometry([], [], [], [], null, [new GeometryPath(27_273_042_316_900, 27_273_042_316_900, PathFillMode.None, false, false, [])]).Validate();
    }

    // ---- Validation: commands without a start point ----

    [TestMethod]
    public void A_path_that_does_not_start_with_moveTo_names_the_command()
    {
        IsProblem(WithPath(new LineToCommand(Pt(1, 1))), "Path 0, command 0 (lnTo)", "moveTo");
        IsProblem(WithPath(new ArcToCommand(Lit(1), Lit(1), Lit(0), Lit(1))), "Path 0, command 0 (arcTo)");
        IsProblem(WithPath(new QuadraticBezierToCommand(Pt(1, 1), Pt(2, 2))), "Path 0, command 0 (quadBezTo)");
        IsProblem(WithPath(new CubicBezierToCommand(Pt(1, 1), Pt(2, 2), Pt(3, 3))), "Path 0, command 0 (cubicBezTo)");
        IsProblem(WithPath(new CloseCommand()), "Path 0, command 0 (close)", "no open figure");
    }

    [TestMethod]
    public void The_path_index_and_command_index_are_zero_based_and_name_the_later_path()
    {
        var good = new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new MoveToCommand(Pt(0, 0)), new LineToCommand(Pt(1, 1))]);
        var bad = new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new LineToCommand(Pt(1, 1))]);

        IsProblem(new CustomGeometry([], [], [], [], null, [good, good, bad]), "Path 2, command 0 (lnTo)");
    }

    [TestMethod]
    public void A_missing_command_or_path_is_reported_with_its_index()
    {
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new LineToCommand(Pt(1, 1)), null!), "Path 0, command 2", "missing");
        var good = new GeometryPath(0, 0, PathFillMode.Normal, true, true, []);
        IsProblem(new CustomGeometry([], [], [], [], null, [good, null!]), "Path 1 is missing");
        IsProblem(new CustomGeometry([], [], [null!], [], null, []), "Handle 0 is missing");
    }

    // ---- Validation: negative extents ----

    [TestMethod]
    public void A_negative_path_width_or_height_names_the_path()
    {
        var good = new GeometryPath(0, 0, PathFillMode.Normal, true, true, []);

        IsProblem(new CustomGeometry([], [], [], [], null, [good, new GeometryPath(-1, 10, PathFillMode.Normal, true, true, [])]), "Path 1", "negative extent", "width -1");
        IsProblem(new CustomGeometry([], [], [], [], null, [new GeometryPath(10, -5, PathFillMode.Normal, true, true, [])]), "Path 0", "negative extent", "height -5");
        IsProblem(new CustomGeometry([], [], [], [], null, [new GeometryPath(long.MinValue, 0, PathFillMode.Normal, true, true, [])]), "Path 0", "negative extent");
    }

    [TestMethod]
    public void A_path_extent_beyond_the_positive_coordinate_range_is_rejected()
    {
        IsProblem(new CustomGeometry([], [], [], [], null, [new GeometryPath(27_273_042_316_901, 1, PathFillMode.Normal, true, true, [])]), "Path 0", "27273042316900");
        IsProblem(new CustomGeometry([], [], [], [], null, [new GeometryPath(1, long.MaxValue, PathFillMode.Normal, true, true, [])]), "Path 0", "27273042316900");
    }

    [TestMethod]
    public void A_fill_mode_outside_the_enumeration_is_rejected()
    {
        IsProblem(new CustomGeometry([], [], [], [], null, [new GeometryPath(0, 0, (PathFillMode)6, true, true, [])]), "Path 0", "fill mode", "6");
        IsProblem(new CustomGeometry([], [], [], [], null, [new GeometryPath(0, 0, (PathFillMode)(-1), true, true, [])]), "Path 0", "fill mode");
    }

    // ---- Validation: literals the file cannot hold ----

    [TestMethod]
    public void A_literal_beyond_the_limit_in_a_command_names_the_path_command_and_member()
    {
        long over = Limit + 1;

        IsProblem(WithPath(new MoveToCommand(Pt(over, 0))), "Path 0, command 0 (moveTo) point x", "1099511627777");
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new LineToCommand(Pt(0, -over))), "Path 0, command 1 (lnTo) point y", "-1099511627777");
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new ArcToCommand(Lit(over), Lit(1), Lit(0), Lit(0))), "command 1 (arcTo) wR");
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new ArcToCommand(Lit(1), Lit(over), Lit(0), Lit(0))), "command 1 (arcTo) hR");
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new ArcToCommand(Lit(1), Lit(1), Lit(over), Lit(0))), "command 1 (arcTo) stAng");
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new ArcToCommand(Lit(1), Lit(1), Lit(0), Lit(long.MinValue))), "command 1 (arcTo) swAng");
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new QuadraticBezierToCommand(Pt(over, 0), Pt(0, 0))), "command 1 (quadBezTo) control point x");
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new QuadraticBezierToCommand(Pt(0, 0), Pt(0, long.MaxValue))), "command 1 (quadBezTo) end point y");
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new CubicBezierToCommand(Pt(over, 0), Pt(0, 0), Pt(0, 0))), "command 1 (cubicBezTo) first control point x");
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new CubicBezierToCommand(Pt(0, 0), Pt(0, over), Pt(0, 0))), "command 1 (cubicBezTo) second control point y");
        IsProblem(WithPath(new MoveToCommand(Pt(0, 0)), new CubicBezierToCommand(Pt(0, 0), Pt(0, 0), Pt(over, 0))), "command 1 (cubicBezTo) end point x");
    }

    [TestMethod]
    public void The_first_problem_in_path_order_is_the_one_reported()
    {
        var bad0 = new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new MoveToCommand(Pt(0, 0)), new LineToCommand(Pt(Limit + 1, 0)), new LineToCommand(Pt(0, Limit + 1))]);
        var bad1 = new GeometryPath(-1, 0, PathFillMode.Normal, true, true, []);

        IsProblem(new CustomGeometry([], [], [], [], null, [bad0, bad1]), "Path 0, command 1 (lnTo) point x");
    }

    [TestMethod]
    public void Literals_in_formulas_handles_sites_and_the_text_rectangle_are_checked()
    {
        long over = Limit + 1;
        var path = new GeometryPath(0, 0, PathFillMode.Normal, true, true, []);

        IsProblem(
            new CustomGeometry([new GeometryGuide("adj", new GuideFormula(GuideOperator.Value, Lit(over)))], [], [], [], null, [path]),
            "Adjust value 0 ('adj') operand 1");
        IsProblem(
            new CustomGeometry([], [Gd("ok", "val 1"), new GeometryGuide("g", new GuideFormula(GuideOperator.AddSubtract, Lit(1), Lit(2), Lit(-over)))], [], [], null, []),
            "Guide 1 ('g') operand 3");
        IsProblem(
            new CustomGeometry([], [], [new XYHandle(Pt(0, 0), "adj", Lit(0), Lit(over), null, null, null)], [], null, []),
            "Handle 0 maxX");
        IsProblem(
            new CustomGeometry([], [], [new PolarHandle(Pt(0, over), null, null, null, "ang", null, null)], [], null, []),
            "Handle 0 position y");
        IsProblem(
            new CustomGeometry([], [], [], [new ConnectionSite(Lit(0), Pt(0, 0)), new ConnectionSite(Lit(over), Pt(0, 0))], null, []),
            "Connection site 1 angle");
        IsProblem(
            new CustomGeometry([], [], [], [], new GeometryTextRect(Lit(0), Lit(0), Lit(0), Lit(-over)), []),
            "Text rectangle bottom");
    }

    [TestMethod]
    public void A_default_guide_has_no_name_and_is_rejected()
    {
        IsProblem(new CustomGeometry([default], [], [], [], null, []), "Adjust value 0", "empty");
        IsProblem(new CustomGeometry([], [default], [], [], null, []), "Guide 0", "empty");
    }

    [TestMethod]
    public void A_handle_binding_name_must_be_a_guide_name()
    {
        IsProblem(new CustomGeometry([], [], [new XYHandle(Pt(0, 0), string.Empty, null, null, null, null, null)], [], null, []), "Handle 0 gdRefX", "empty");
        IsProblem(new CustomGeometry([], [], [new PolarHandle(Pt(0, 0), null, null, null, "has space", null, null)], [], null, []), "Handle 0 gdRefAng", "printable ASCII");
    }
}
