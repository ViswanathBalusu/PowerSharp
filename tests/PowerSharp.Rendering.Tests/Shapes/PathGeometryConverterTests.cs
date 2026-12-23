// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.ShapeConversion;

/// <summary>Display-list paths as custom geometry (FR-SHP-168, T09.26.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-168")]
public sealed class PathGeometryConverterTests
{
    private static readonly string[] s_commands = ["MoveToCommand", "LineToCommand", "QuadraticBezierToCommand", "CubicBezierToCommand", "CloseCommand"];

    [TestMethod]
    public void EveryVerb_BecomesItsCommand_InTheSpaceOfTheBounds()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(10, 20))
            .LineTo(new Vector2(110, 20))
            .QuadTo(new Vector2(110, 70), new Vector2(60, 70))
            .CubicTo(new Vector2(40, 70), new Vector2(10, 50), new Vector2(10, 20))
            .Close()
            .ToPath();

        CustomGeometry geometry = PathGeometryConverter.FromPath(path);

        GeometryPath converted = geometry.Paths.Single();
        Assert.AreEqual(1_270_000, converted.Width);
        Assert.AreEqual(635_000, converted.Height);
        CollectionAssert.AreEqual(
            s_commands,
            converted.Commands.Select(static command => command.GetType().Name).ToArray());
    }

    [TestMethod]
    public void AStraightLine_HasASpaceOfOneUnitAcross()
    {
        var line = new PathBuilder().MoveTo(new Vector2(0, 5)).LineTo(new Vector2(72, 5)).ToPath();

        GeometryPath converted = PathGeometryConverter.FromPath(line).Paths.Single();

        Assert.AreEqual(1, converted.Height);
        Assert.AreEqual(914_400, converted.Width);
    }

    [TestMethod]
    public void AnEmptyPath_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => PathGeometryConverter.FromPath(Path.Empty));
    }
}
