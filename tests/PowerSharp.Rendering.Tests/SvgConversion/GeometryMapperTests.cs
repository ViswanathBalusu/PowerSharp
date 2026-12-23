// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SvgConversion;

/// <summary>T14.20.01: groups, paths and basic shapes keep their places (spec 14 section 6.10, FR-IMG-570).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-570")]
public sealed class GeometryMapperTests
{
    [TestMethod]
    public void ShapesAndGroups_KeepTheirPositions()
    {
        using var scene = new SvgCase(
            "<rect x=\"10\" y=\"20\" width=\"30\" height=\"40\" fill=\"#C00000\"/>"
            + "<g transform=\"translate(100 50) scale(2)\"><circle cx=\"20\" cy=\"20\" r=\"10\" fill=\"#0070C0\"/><rect width=\"5\" height=\"5\"/></g>");

        Shape[] top = [.. scene.Group.Shapes];
        Assert.AreEqual(2, top.Length);
        AssertFrame(top[0], 10, 20, 30, 40);
        var group = (GroupShape)top[1];
        Assert.AreEqual(2, group.Shapes.Count);
        AssertFrame(group.Shapes[0], 120, 70, 40, 40);
        AssertFrame(group.Shapes[1], 100, 50, 10, 10);

        // The child space of a group is the space of its parent.
        Assert.AreEqual(group.Transform!.Offset, group.Transform.ChildOffset);
        Assert.AreEqual(group.Transform.Extent, group.Transform.ChildExtent);
        Assert.AreEqual(100 * SvgCase.Px, group.Transform.Offset!.Value.X.Emu);
    }

    [TestMethod]
    public void Arcs_BecomeCubicCurves_AndTheOutlinesMatch()
    {
        using var scene = new SvgCase(
            "<path d=\"M20 100 A80 80 0 0 1 180 100 L140 100 A40 40 0 0 0 60 100 Z\" fill=\"#333333\"/>"
            + "<polygon points=\"100,110 130,190 60,140 140,140 70,190\" fill=\"#00B050\"/>"
            + "<ellipse cx=\"170\" cy=\"170\" rx=\"25\" ry=\"15\" fill=\"#7030A0\"/>");

        var arc = (CustomGeometry)((AutoShape)scene.Leaves[0]).Geometry!;
        Assert.IsTrue(arc.Paths.Single().Commands.OfType<CubicBezierToCommand>().Any());
        Assert.IsFalse(arc.Paths.Single().Commands.OfType<ArcToCommand>().Any());
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }

    private static void AssertFrame(Shape shape, int x, int y, int width, int height)
    {
        DeclaredTransform transform = shape.Transform!;
        Assert.AreEqual(
            (x * SvgCase.Px, y * SvgCase.Px, width * SvgCase.Px, height * SvgCase.Px),
            (transform.Offset!.Value.X.Emu, transform.Offset.Value.Y.Emu, transform.Extent!.Value.Width.Emu, transform.Extent.Value.Height.Emu));
    }
}