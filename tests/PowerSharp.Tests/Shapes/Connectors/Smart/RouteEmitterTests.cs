// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Connectors.Smart;

/// <summary>Emission of a route (T09.25.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-189")]
public sealed class RouteEmitterTests
{
    private static readonly (long X, long Y)[] s_stairs = [(0, 0), (100_000, 0), (100_000, 100_000), (200_000, 100_000), (200_000, 200_000), (300_000, 200_000), (300_000, 300_000)];

    [TestMethod]
    [DataRow(2, PresetShape.BentConnector3)]
    [DataRow(3, PresetShape.BentConnector2)]
    [DataRow(4, PresetShape.BentConnector3)]
    [DataRow(5, PresetShape.BentConnector4)]
    [DataRow(6, PresetShape.BentConnector5)]
    public void UpToFourBends_AreABentConnector(int count, PresetShape preset)
    {
        (ShapeGeometry geometry, _) = RouteEmitter.Emit([.. s_stairs.Take(count)], RouteSide.Right);

        Assert.AreEqual(preset, ((PresetGeometry)geometry).Preset);
    }

    [TestMethod]
    public void OneBend_IsPlacedByItsEnds()
    {
        (_, ShapePose pose) = RouteEmitter.Emit([(0, 0), (100_000, 0), (100_000, 50_000)], RouteSide.Right);

        Assert.AreEqual(new ShapePose(50_000, 25_000, 100_000, 50_000, Angle.Zero, false, false), pose);
    }

    [TestMethod]
    public void MoreBends_AreOneOpenPathOfACustomGeometry()
    {
        (ShapeGeometry geometry, ShapePose pose) = RouteEmitter.Emit(s_stairs, RouteSide.Right);

        GeometryPath path = ((CustomGeometry)geometry).Paths.Single();
        Assert.AreEqual((PathFillMode.None, true, 300_000L, 300_000L), (path.Fill, path.Stroke, path.Width, path.Height));
        Assert.HasCount(7, path.Commands);
        Assert.AreEqual(new LineToCommand(new GeometryPoint(GeometryValue.Of(100_000), GeometryValue.Of(100_000))), path.Commands[2]);
        Assert.AreEqual(new ShapePose(150_000, 150_000, 300_000, 300_000, Angle.Zero, false, false), pose);
        Assert.IsTrue(SmartRouter.IsOrthogonalPath(geometry));
    }
}
