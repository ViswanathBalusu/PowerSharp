// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>T17.14.02 and RR-CHR-151.</summary>
[TestClass]
public sealed class BarSolidsTests
{
    private const int Segments = 24;

    // A bar from 2 to 6 that is 2 wide and 4 deep, with its tip at 10.
    private static SceneSolid Create(BarShape shape, bool isHorizontal = false, double end = 6, double apex = 10)
    {
        SceneCell cell = isHorizontal ? new SceneCell(2, end, 0, 2, 0, 4) : new SceneCell(0, 2, 2, end, 0, 4);
        return BarSolids.Create(shape, new BarBody(cell, isHorizontal, 2, end, 2, apex), Segments);
    }

    // Every edge belongs to two faces, and every normal points outwards.
    private static void AssertClosed(SceneSolid solid, ScenePoint inside)
    {
        var edges = new Dictionary<(ScenePoint, ScenePoint), int>();
        foreach (SolidFace face in solid.Faces)
        {
            Assert.IsGreaterThan(0, face.Normal.Dot(face.Points[0] - inside));
            Assert.AreEqual(1, face.Normal.Dot(face.Normal), 1e-9);
            for (int i = 0; i < face.Points.Length; i++)
            {
                (ScenePoint a, ScenePoint b) = (Round(face.Points[i]), Round(face.Points[(i + 1) % face.Points.Length]));
                if (a != b)
                {
                    (ScenePoint, ScenePoint) key = (a.X, a.Y, a.Z).CompareTo((b.X, b.Y, b.Z)) < 0 ? (a, b) : (b, a);
                    edges[key] = edges.GetValueOrDefault(key) + 1;
                }
            }
        }

        Assert.IsTrue(edges.Values.All(static count => count == 2));

        static ScenePoint Round(ScenePoint point)
        {
            return new ScenePoint(Math.Round(point.X, 9) + 0.0, Math.Round(point.Y, 9) + 0.0, Math.Round(point.Z, 9) + 0.0);
        }
    }

    [TestMethod]
    [DataRow(BarShape.Box, 6)]
    [DataRow(BarShape.Pyramid, 6)]
    [DataRow(BarShape.PyramidToMax, 6)]
    [DataRow(BarShape.Cylinder, Segments + 2)]
    [DataRow(BarShape.Cone, Segments + 2)]
    [DataRow(BarShape.ConeToMax, Segments + 2)]
    public void Create_Shape_IsClosed(BarShape shape, int faces)
    {
        foreach (bool isHorizontal in new[] { false, true })
        {
            SceneSolid solid = Create(shape, isHorizontal);

            Assert.HasCount(faces, solid.Faces);
            AssertClosed(solid, isHorizontal ? new ScenePoint(4, 1, 2) : new ScenePoint(1, 4, 2));
        }
    }

    // A bar that ends at its tip has no upper face.
    [TestMethod]
    [DataRow(BarShape.Pyramid, 5)]
    [DataRow(BarShape.Cone, Segments + 1)]
    public void Create_WholeTip_HasNoEnd(BarShape shape, int faces)
    {
        SceneSolid solid = Create(shape, apex: 6);

        Assert.HasCount(faces, solid.Faces);
        AssertClosed(solid, new ScenePoint(1, 3, 2));
    }

    // Half of the way to the tip, the bar has half of its width: from 0.5 to 1.5, and from 1 to 3 in depth.
    [TestMethod]
    [DataRow(BarShape.Cone)]
    [DataRow(BarShape.PyramidToMax)]
    public void Create_Frustum_NarrowsTowardsTheTip(BarShape shape)
    {
        ScenePoint[] top = [.. Create(shape).Faces.SelectMany(static face => face.Points).Where(static point => point.Y == 6)];

        Assert.AreEqual(0.5, top.Min(static point => point.X), 1e-9);
        Assert.AreEqual(1.5, top.Max(static point => point.X), 1e-9);
        Assert.AreEqual(1, top.Min(static point => point.Z), 1e-9);
        Assert.AreEqual(3, top.Max(static point => point.Z), 1e-9);
    }

    [TestMethod]
    public void Create_WithoutHeight_IsFlatAndFinite()
    {
        SceneSolid solid = Create(BarShape.Cone, end: 2, apex: 2);

        Assert.IsTrue(solid.Faces.All(static face => double.IsFinite(face.Normal.X + face.Normal.Y + face.Normal.Z)));
    }
}
