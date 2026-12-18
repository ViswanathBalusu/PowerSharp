// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// The editing methods of <see cref="CustomGeometry"/> (T09.04.05, FR-SHP-164): each returns new geometry with the change applied
/// and checked, index checks, rejection with the path and command index, and the source left untouched.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-164")]
public sealed class CustomGeometryEditingTests
{
    private static GeometryPoint Pt(long x, long y)
    {
        return new GeometryPoint(GeometryValue.Of(x), GeometryValue.Of(y));
    }

    private static GeometryGuide Gd(string name, string formula)
    {
        return new GeometryGuide(name, GuideFormula.Parse(formula, name));
    }

    private static GeometryPath Triangle(long size = 10)
    {
        return new GeometryPath(
            size,
            size,
            PathFillMode.Normal,
            true,
            true,
            [new MoveToCommand(Pt(0, size)), new LineToCommand(Pt(size / 2, 0)), new LineToCommand(Pt(size, size)), new CloseCommand()]);
    }

    private static GeometryPath Polyline()
    {
        return new GeometryPath(0, 0, PathFillMode.None, true, true, [new MoveToCommand(Pt(1, 1)), new LineToCommand(Pt(2, 2))]);
    }

    private static CustomGeometry Sample()
    {
        return new CustomGeometry(
            [Gd("adj", "val 25000")],
            [Gd("x1", "*/ w adj 100000"), Gd("y1", "val 5")],
            [new XYHandle(Pt(1, 2), "adj", null, null, null, null, null)],
            [new ConnectionSite(GeometryValue.Of(0), Pt(5, 0))],
            new GeometryTextRect(GeometryValue.Of(0), GeometryValue.Of(0), GeometryValue.Guide("r"), GeometryValue.Guide("b")),
            [Triangle(), Polyline()]);
    }

    private static void AssertList<T>(IReadOnlyList<T> expected, IReadOnlyList<T> actual)
    {
        CollectionAssert.AreEqual(expected.ToArray(), actual.ToArray());
    }

    private static void AssertProblem(Action edit, params string[] fragments)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(edit);
        foreach (string fragment in fragments)
        {
            StringAssert.Contains(error.Message, fragment);
        }
    }

    // ---- Paths ----

    [TestMethod]
    public void WithPath_replaces_the_path_at_the_index_and_keeps_everything_else()
    {
        CustomGeometry source = Sample();
        GeometryPath replacement = Triangle(40);

        CustomGeometry edited = source.WithPath(1, replacement);

        AssertList([source.Paths[0], replacement], edited.Paths);
        Assert.AreSame(source.Paths[0], edited.Paths[0], "an untouched path is shared");
        Assert.AreEqual(source with { Paths = [source.Paths[0], replacement] }, edited);
        AssertList(source.Guides, edited.Guides);
        Assert.AreEqual(source.TextRect, edited.TextRect);
        Assert.AreEqual(Sample(), source, "the source is not changed");
    }

    [TestMethod]
    public void WithInsertedPath_inserts_before_the_path_at_the_index_and_adds_last_at_the_count()
    {
        CustomGeometry source = Sample();
        GeometryPath extra = Triangle(7);

        CustomGeometry first = source.WithInsertedPath(0, extra);
        CustomGeometry middle = source.WithInsertedPath(1, extra);
        CustomGeometry last = source.WithInsertedPath(2, extra);

        AssertList([extra, source.Paths[0], source.Paths[1]], first.Paths);
        AssertList([source.Paths[0], extra, source.Paths[1]], middle.Paths);
        AssertList([source.Paths[0], source.Paths[1], extra], last.Paths);
        Assert.AreEqual(Sample(), source);
    }

    [TestMethod]
    public void WithoutPath_removes_the_path_at_the_index()
    {
        CustomGeometry source = Sample();

        AssertList([source.Paths[1]], source.WithoutPath(0).Paths);
        AssertList([source.Paths[0]], source.WithoutPath(1).Paths);
        Assert.IsEmpty(source.WithoutPath(0).WithoutPath(0).Paths);
        Assert.AreEqual(Sample(), source);
    }

    [TestMethod]
    public void A_path_that_is_not_valid_is_rejected_with_its_index_in_the_result()
    {
        CustomGeometry source = Sample();
        var negative = new GeometryPath(-1, 5, PathFillMode.Normal, true, true, []);
        var noStart = new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new LineToCommand(Pt(1, 1))]);

        AssertProblem(() => source.WithPath(1, negative), "Path 1", "negative");
        AssertProblem(() => source.WithInsertedPath(0, noStart), "Path 0, command 0 (lnTo)");
        AssertProblem(() => source.WithInsertedPath(2, noStart), "Path 2, command 0 (lnTo)");
        Assert.AreEqual(Sample(), source);
    }

    [TestMethod]
    public void Path_indexes_are_checked()
    {
        CustomGeometry source = Sample();

        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithPath(-1, Polyline()));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithPath(2, Polyline()));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithInsertedPath(-1, Polyline()));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithInsertedPath(3, Polyline()));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithoutPath(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithoutPath(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CustomGeometry([], [], [], [], null, []).WithoutPath(0));
        Assert.Throws<ArgumentNullException>(() => source.WithPath(0, null!));
        Assert.Throws<ArgumentNullException>(() => source.WithInsertedPath(0, null!));
    }

    // ---- Commands ----

    [TestMethod]
    public void WithCommand_replaces_a_command()
    {
        CustomGeometry source = Sample();
        var moved = new LineToCommand(Pt(5, 5));

        CustomGeometry edited = source.WithCommand(0, 1, moved);

        AssertList(
            [new MoveToCommand(Pt(0, 10)), moved, new LineToCommand(Pt(10, 10)), new CloseCommand()],
            edited.Paths[0].Commands);
        Assert.AreEqual(10, edited.Paths[0].Width, "the path members are kept");
        Assert.AreSame(source.Paths[1], edited.Paths[1]);
        Assert.AreEqual(new LineToCommand(Pt(5, 0)), source.Paths[0].Commands[1], "the source is not changed");
        Assert.AreEqual(Sample(), source);
    }

    [TestMethod]
    public void WithCommand_can_replace_the_first_moveTo_with_another_moveTo()
    {
        CustomGeometry edited = Sample().WithCommand(1, 0, new MoveToCommand(Pt(9, 9)));

        Assert.AreEqual(new MoveToCommand(Pt(9, 9)), edited.Paths[1].Commands[0]);
    }

    [TestMethod]
    public void WithInsertedCommand_inserts_before_the_command_at_the_index_and_adds_last_at_the_count()
    {
        CustomGeometry source = Sample();
        var line = new LineToCommand(Pt(3, 3));

        AssertList(
            [source.Paths[1].Commands[0], line, source.Paths[1].Commands[1]],
            source.WithInsertedCommand(1, 1, line).Paths[1].Commands);
        AssertList(
            [source.Paths[1].Commands[0], source.Paths[1].Commands[1], line],
            source.WithInsertedCommand(1, 2, line).Paths[1].Commands);
        AssertList(
            [new MoveToCommand(Pt(0, 0)), source.Paths[1].Commands[0], source.Paths[1].Commands[1]],
            source.WithInsertedCommand(1, 0, new MoveToCommand(Pt(0, 0))).Paths[1].Commands);
        Assert.AreEqual(Sample(), source);
    }

    [TestMethod]
    public void WithoutCommand_removes_a_command()
    {
        CustomGeometry source = Sample();

        AssertList(
            [source.Paths[0].Commands[0], source.Paths[0].Commands[2], source.Paths[0].Commands[3]],
            source.WithoutCommand(0, 1).Paths[0].Commands);
        AssertList([source.Paths[1].Commands[0]], source.WithoutCommand(1, 1).Paths[1].Commands);
        Assert.AreEqual(Sample(), source);
    }

    [TestMethod]
    public void A_moveTo_that_is_followed_by_another_moveTo_can_be_removed()
    {
        var path = new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new MoveToCommand(Pt(0, 0)), new MoveToCommand(Pt(1, 1)), new LineToCommand(Pt(2, 2))]);
        var source = new CustomGeometry([], [], [], [], null, [path]);

        CustomGeometry edited = source.WithoutCommand(0, 0);

        AssertList([new MoveToCommand(Pt(1, 1)), new LineToCommand(Pt(2, 2))], edited.Paths[0].Commands);
    }

    [TestMethod]
    public void Removing_the_leading_moveTo_of_a_path_that_draws_is_refused_because_a_path_starts_with_moveTo()
    {
        CustomGeometry source = Sample();

        // The rule of Validate (FR-SHP-162); see the open question of the chapter about T09.04.01.
        AssertProblem(() => source.WithoutCommand(0, 0), "Path 0, command 0 (lnTo)", "moveTo");
        AssertProblem(() => source.WithoutCommand(1, 0), "Path 1, command 0 (lnTo)");
        Assert.AreEqual(Sample(), source);

        // A path with only a moveTo has nothing that draws, so the moveTo can go.
        var lone = new CustomGeometry([], [], [], [], null, [new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new MoveToCommand(Pt(0, 0))])]);
        Assert.IsEmpty(lone.WithoutCommand(0, 0).Paths[0].Commands);
    }

    [TestMethod]
    public void A_command_that_makes_the_path_invalid_is_rejected_with_the_path_and_command_index()
    {
        CustomGeometry source = Sample();
        long beyond = (1L << 40) + 1;

        AssertProblem(() => source.WithCommand(1, 1, new LineToCommand(Pt(beyond, 0))), "Path 1, command 1 (lnTo)", "beyond");
        AssertProblem(() => source.WithInsertedCommand(0, 0, new LineToCommand(Pt(1, 1))), "Path 0, command 0 (lnTo)");
        AssertProblem(
            () => source.WithInsertedCommand(0, 3, new ArcToCommand(GeometryValue.Of(1), GeometryValue.Of(beyond), GeometryValue.Of(0), GeometryValue.Of(0))),
            "Path 0, command 3 (arcTo)",
            "hR");
        Assert.AreEqual(Sample(), source);
    }

    [TestMethod]
    public void Command_indexes_are_checked()
    {
        CustomGeometry source = Sample();
        var line = new LineToCommand(Pt(1, 1));

        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithCommand(-1, 0, line));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithCommand(2, 0, line));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithCommand(0, 4, line));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithCommand(0, -1, line));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithInsertedCommand(2, 0, line));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithInsertedCommand(0, 5, line));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithInsertedCommand(0, -1, line));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithoutCommand(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithoutCommand(2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.WithoutCommand(1, 2));
        Assert.Throws<ArgumentNullException>(() => source.WithCommand(0, 0, null!));
        Assert.Throws<ArgumentNullException>(() => source.WithInsertedCommand(0, 0, null!));

        Assert.AreEqual("pathIndex", Assert.Throws<ArgumentOutOfRangeException>(() => source.WithCommand(2, 0, line)).ParamName);
        Assert.AreEqual("commandIndex", Assert.Throws<ArgumentOutOfRangeException>(() => source.WithoutCommand(0, 9)).ParamName);
    }

    // ---- Guides ----

    [TestMethod]
    public void WithGuide_adds_a_guide_after_the_others_when_the_name_is_new()
    {
        CustomGeometry source = Sample();

        CustomGeometry edited = source.WithGuide("x2", GuideFormula.Parse("+- x1 0 5", "x2"));

        AssertList([source.Guides[0], source.Guides[1], Gd("x2", "+- x1 0 5")], edited.Guides);
        AssertList(source.AdjustValues, edited.AdjustValues);
        Assert.AreSame(source.Paths[0], edited.Paths[0]);
        Assert.HasCount(2, source.Guides);
        Assert.AreEqual(Sample(), source);
    }

    [TestMethod]
    public void WithGuide_replaces_the_formula_of_the_guide_with_the_name()
    {
        CustomGeometry source = Sample();

        CustomGeometry edited = source.WithGuide("x1", GuideFormula.Parse("val 7", "x1"));

        AssertList([Gd("x1", "val 7"), source.Guides[1]], edited.Guides);
        Assert.AreEqual("*/ w adj 100000", source.Guides[0].Formula.ToString());
    }

    [TestMethod]
    public void WithGuide_changes_the_last_definition_of_a_repeated_name_and_leaves_adjust_values_alone()
    {
        var source = new CustomGeometry([Gd("a", "val 1")], [Gd("g", "val 1"), Gd("h", "val 2"), Gd("g", "val 3")], [], [], null, []);

        CustomGeometry edited = source.WithGuide("g", GuideFormula.Parse("val 9", "g"));
        CustomGeometry adjust = source.WithGuide("a", GuideFormula.Parse("val 9", "a"));

        AssertList([Gd("g", "val 1"), Gd("h", "val 2"), Gd("g", "val 9")], edited.Guides);
        AssertList(source.AdjustValues, edited.AdjustValues);
        AssertList(source.AdjustValues, adjust.AdjustValues);
        Assert.HasCount(4, adjust.Guides);
        Assert.AreEqual(Gd("a", "val 9"), adjust.Guides[3]);
    }

    [TestMethod]
    public void WithGuide_rejects_a_name_or_literal_the_file_cannot_hold_and_null_arguments()
    {
        CustomGeometry source = Sample();
        var formula = GuideFormula.Parse("val 1", "g");

        AssertProblem(() => source.WithGuide(string.Empty, formula), "Guide 2", "empty");
        AssertProblem(() => source.WithGuide("a b", formula), "Guide 2", "printable ASCII");
        AssertProblem(() => source.WithGuide("x1", new GuideFormula(GuideOperator.Value, GeometryValue.Of((1L << 40) + 1))), "Guide 0 ('x1')", "operand 1");
        Assert.Throws<ArgumentNullException>(() => source.WithGuide(null!, formula));
        Assert.Throws<ArgumentNullException>(() => source.WithGuide("g", null!));
        Assert.AreEqual(Sample(), source);
    }

    // ---- Scope of the checks ----

    [TestMethod]
    public void An_edit_checks_only_the_part_it_changes()
    {
        // A geometry read from a damaged file may hold a path that is not valid; editing elsewhere is still possible.
        var damaged = new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new LineToCommand(Pt(1, 1))]);
        var source = new CustomGeometry([], [Gd("x", "val 1")], [], [], null, [damaged, Triangle()]);

        CustomGeometry guide = source.WithGuide("y", GuideFormula.Parse("val 2", "y"));
        CustomGeometry command = source.WithInsertedCommand(1, 4, new MoveToCommand(Pt(0, 0)));
        CustomGeometry removed = source.WithoutPath(0);

        Assert.HasCount(2, guide.Guides);
        Assert.HasCount(5, command.Paths[1].Commands);
        AssertList([source.Paths[1]], removed.Paths);
        Assert.IsTrue(removed.TryValidate(out _));
        AssertProblem(() => source.WithCommand(0, 0, new LineToCommand(Pt(2, 2))), "Path 0, command 0 (lnTo)");
    }

    [TestMethod]
    public void An_edited_geometry_evaluates_with_the_edit_and_the_source_as_before()
    {
        // The triangle has a 10 x 10 path space, so a 1000 x 500 shape scales x by 100 and y by 50. The new path is in shape units.
        CustomGeometry source = Sample() with { Paths = [Triangle()] };
        EvaluatedGeometry before = GeometryEvaluator.Evaluate(source, new Length(1000), new Length(500));

        var line = new LineToCommand(new GeometryPoint(GeometryValue.Guide("x1"), GeometryValue.Guide("y1")));
        CustomGeometry edited = source
            .WithCommand(0, 1, new LineToCommand(Pt(2, 1)))
            .WithoutCommand(0, 2)
            .WithInsertedPath(1, new GeometryPath(0, 0, PathFillMode.None, true, true, [new MoveToCommand(Pt(1, 1)), line]))
            .WithGuide("y1", GuideFormula.Parse("+- x1 7 0", "y1"));
        EvaluatedGeometry after = GeometryEvaluator.Evaluate(edited, new Length(1000), new Length(500));

        static EvaluatedSegment Segment(SegmentKind kind, double x = 0, double y = 0)
        {
            return new EvaluatedSegment(kind, x, y, 0, 0, 0, 0);
        }

        EvaluatedSegment[] triangle =
            [Segment(SegmentKind.MoveTo, 0, 500), Segment(SegmentKind.LineTo, 500, 0), Segment(SegmentKind.LineTo, 1000, 500), Segment(SegmentKind.Close)];
        AssertList(triangle, before.Paths.Single().Segments);
        AssertList([Segment(SegmentKind.MoveTo, 0, 500), Segment(SegmentKind.LineTo, 200, 50), Segment(SegmentKind.Close)], after.Paths[0].Segments);
        AssertList([Segment(SegmentKind.MoveTo, 1, 1), Segment(SegmentKind.LineTo, 250, 257)], after.Paths[1].Segments);
        AssertList(triangle, GeometryEvaluator.Evaluate(source, new Length(1000), new Length(500)).Paths.Single().Segments);
    }

    [TestMethod]
    public void Edits_chain_and_the_result_validates()
    {
        CustomGeometry result = Sample()
            .WithoutPath(1)
            .WithInsertedCommand(0, 3, new LineToCommand(Pt(5, 5)))
            .WithCommand(0, 1, new LineToCommand(Pt(4, 0)))
            .WithGuide("x1", GuideFormula.Parse("val 3", "x1"))
            .WithInsertedPath(1, Polyline());

        Assert.IsTrue(result.TryValidate(out string? problem), problem);
        Assert.HasCount(2, result.Paths);
        AssertList(
            [new MoveToCommand(Pt(0, 10)), new LineToCommand(Pt(4, 0)), new LineToCommand(Pt(10, 10)), new LineToCommand(Pt(5, 5)), new CloseCommand()],
            result.Paths[0].Commands);
        Assert.AreEqual(Gd("x1", "val 3"), result.Guides[0]);
    }
}
