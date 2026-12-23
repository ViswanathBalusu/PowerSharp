// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Suites;

/// <summary>
/// Where shapes lie on the page (T24.25.03, TR-SCN-004, spec 24 section 6.2): snapshots, and next to them the corners of every shape. The corners were worked out
/// by hand from the formulas of the specification: flip and turn about the center, clockwise with y down, and for a child the scale and the place of its groups.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-004")]
public sealed class TransformSuite
{
    private const double Tolerance = 0.001;

    [TestMethod]
    [Requirement("TR-SCN-001")]
    [DataRow("transforms")]
    [DataRow("groups")]
    public void Group_MatchesItsSnapshots(string group)
    {
        SuiteRunner.Run(group);
    }

    /// <summary>The corners are those of the local points (0, 0), (w, 0), (w, h) and (0, h), so that a flip shows in their order.</summary>
    [TestMethod]
    [Requirement("FR-SCN-090")]
    [DataRow("transforms", "Rotations", "by30", 119.19873, 78.34937, 205.80127, 128.34937, 180.80127, 171.65063, 94.19873, 121.65063)]
    [DataRow("transforms", "Rotations", "by90", 375, 75, 375, 175, 325, 175, 325, 75)]
    [DataRow("transforms", "Rotations", "by180", 600, 150, 500, 150, 500, 100, 600, 100)]
    [DataRow("transforms", "Rotations", "byMinus45", 696.96699, 142.67767, 767.67767, 71.96699, 803.03301, 107.32233, 732.32233, 178.03301)]
    [DataRow("transforms", "Flips", "horizontal0", 200, 100, 100, 100, 100, 150, 200, 150)]
    [DataRow("transforms", "Flips", "vertical0", 300, 150, 400, 150, 400, 100, 300, 100)]
    [DataRow("transforms", "Flips", "both0", 600, 150, 500, 150, 500, 100, 600, 100)]
    [DataRow("transforms", "Flips", "horizontal30", 205.80127, 278.34937, 119.19873, 228.34937, 94.19873, 271.65063, 180.80127, 321.65063)]
    [DataRow("transforms", "Flips", "vertical30", 294.19873, 271.65063, 380.80127, 321.65063, 405.80127, 278.34937, 319.19873, 228.34937)]
    [DataRow("transforms", "Flips", "both30", 580.80127, 321.65063, 494.19873, 271.65063, 519.19873, 228.34937, 605.80127, 278.34937)]
    [DataRow("transforms", "RotatedAndFlipped", "turned", 29.19873, -11.65063, 115.80127, 38.34937, 90.80127, 81.65063, 4.19873, 31.65063)]
    [DataRow("transforms", "RotatedAndFlipped", "mirrored", 230, 60, 130, 60, 130, 10, 230, 10)]
    [DataRow("transforms", "RotatedAndFlipped", "child", 160, 250, 160, 50, 110, 50, 110, 250)]
    [DataRow("groups", "Nested", "leaf", 90, 90, 170, 90, 170, 130, 90, 130)]
    [DataRow("groups", "ChildOffset", "atTheCorner", 100, 100, 160, 100, 160, 130, 100, 130)]
    [DataRow("groups", "ChildOffset", "inside", 200, 160, 320, 160, 320, 250, 200, 250)]
    [DataRow("groups", "TurnedChildren", "onItsSide", 280, 100, 280, 200, 220, 200, 220, 100)]
    [DataRow("groups", "TurnedChildren", "turned", 199.01924, 96.33975, 250.98076, 126.33975, 240.98076, 143.66025, 189.01924, 113.66025)]
    [DataRow("groups", "TurnedGroups", "leaf", 307.32051, 254.64102, 267.32051, 185.35898, 232.67949, 205.35898, 272.67949, 274.64102)]
    public void Corners_AreWhereTheSpecificationPutsThem(string group, string fixture, string shape, double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3)
    {
        using SuitePage page = SuiteRunner.Open(group, fixture);

        Vector2[] corners = page.Of(shape).First(static command => command.Opcode == Opcode.FillPath).Points;

        Assert.HasCount(4, corners);
        double[] expected = [x0, y0, x1, y1, x2, y2, x3, y3];
        double[] actual = [.. corners.SelectMany(static corner => new double[] { corner.X, corner.Y })];
        for (int i = 0; i < 8; i++)
        {
            Assert.AreEqual(expected[i], actual[i], Tolerance, string.Join(' ', corners));
        }
    }

    /// <summary>The outer group doubles the box of the leaf, and not its line of 3 points; no matrix has a scale that would make the line thicker.</summary>
    [TestMethod]
    [Requirement("FR-SCN-047")]
    [Requirement("FR-SCN-090")]
    public void GroupScale_DoesNotChangeTheLineWidth()
    {
        using SuitePage page = SuiteRunner.Open("groups", "Nested");

        DrawnCommand line = page.Of("leaf").Single(static command => command.Opcode == Opcode.StrokePath);

        Assert.AreEqual(3f, line.Stroke!.Width);
        Assert.AreEqual(1f, MathF.Abs(line.ToPage.GetDeterminant()), 1e-5f);
        Assert.IsEmpty(page.Page.Commands(Opcode.PushLayer));
    }
}
