// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Connectors;

/// <summary>Tests of <see cref="StraightRouter"/> (T09.11.02, FR-SHP-183).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-183")]
public sealed class StraightRouterTests
{
    [TestMethod]
    [DataRow(100, 200, 500, 900, 100, 200, 400, 700, false, false, DisplayName = "right and down")]
    [DataRow(500, 200, 100, 900, 100, 200, 400, 700, true, false, DisplayName = "left and down")]
    [DataRow(100, 900, 500, 200, 100, 200, 400, 700, false, true, DisplayName = "right and up")]
    [DataRow(500, 900, 100, 200, 100, 200, 400, 700, true, true, DisplayName = "left and up")]
    [DataRow(100, 200, 501, 200, 100, 200, 401, 0, false, false, DisplayName = "right")]
    [DataRow(100, 901, 100, 200, 100, 200, 0, 701, false, true, DisplayName = "up")]
    [DataRow(100, 200, 100, 200, 100, 200, 0, 0, false, false, DisplayName = "a point")]
    public void TheFrameAndItsFlips_RunFromTheStartToTheEnd(double x1, double y1, double x2, double y2, long x, long y, long width, long height, bool flipH, bool flipV)
    {
        RoutedConnector routed = StraightRouter.Create(ResolvedEnd.Free(x1, y1, x2, y2), ResolvedEnd.Free(x2, y2, x1, y1));

        Assert.AreEqual(PresetGeometry.Create(PresetShape.StraightConnector1), routed.Geometry);
        Assert.AreEqual(new ShapeFrame(new Length(x), new Length(y), new Length(width), new Length(height), Angle.Zero, flipH, flipV), routed.Pose.ToFrameIn(null));
    }

    [TestMethod]
    public void ALine_StaysOne()
    {
        RoutedConnector routed = ConnectorRouter.Route(ResolvedEnd.Free(0, 0, 9, 9), ResolvedEnd.Free(9, 9, 0, 0), ConnectorRouting.Straight, PresetGeometry.Create(PresetShape.Line));

        Assert.AreEqual(PresetShape.Line, routed.Geometry.Preset);
    }
}
