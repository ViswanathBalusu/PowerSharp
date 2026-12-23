// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>T17.14.03 and RR-CHR-152.</summary>
[TestClass]
public sealed class FaceOrderingTests
{
    private const int Size = 48;

    private static readonly double[] s_heights = [0.9, 0.3, 0.6, 0.2, 0.8, 0.5, 0.7, 0.4, 1];

    private static List<SceneCell> Bars()
    {
        return [.. s_heights.Select(static (height, i) => new SceneCell((i % 3) + 0.2, (i % 3) + 0.8, 0, 2 * height, (i / 3) + 0.2, (i / 3) + 0.8))];
    }

    // Draws the numbers of the bars one over the other, and compares them with the nearest bar on the ray of each pixel.
    [TestMethod]
    [DataRow(BarShape.Box)]
    [DataRow(BarShape.Pyramid)]
    [DataRow(BarShape.Cone)]
    [DataRow(BarShape.Cylinder)]
    public void GetOrder_ThreeByThreeBars_NeverCoversANearerOne(BarShape shape)
    {
        List<SceneCell> cells = Bars();
        SceneSolid[] solids = [.. cells.Select(cell => BarSolids.Create(shape, new BarBody(cell, false, 0, cell.Y2, 0, cell.Y2), 12))];
        ScenePoint[] corners = new SceneCell(0, 3, 0, 2, 0, 3).GetCorners();
        foreach (int elevation in new[] { -30, 0, 15, 60 })
        {
            foreach (int rotation in new[] { 0, 20, 45, 110, 200, 315 })
            {
                foreach (bool isRightAngle in new[] { false, true })
                {
                    var projection = ChartProjection.Fit(ChartView.Create(elevation, rotation, 60, isRightAngle), corners, new ChartRect(0, 0, Size, Size));
                    int[] order = FaceOrdering.GetOrder(cells, projection);
                    int[] drawn = new int[Size * Size];
                    int[] nearest = new int[Size * Size];
                    double[] depths = new double[Size * Size];
                    Array.Fill(depths, double.PositiveInfinity);
                    foreach (int i in order)
                    {
                        foreach (SolidFace face in solids[i].Faces.Where(face => projection.IsFacing(face.Points[0], face.Normal)))
                        {
                            Fill(projection, face, (pixel, depth) =>
                            {
                                drawn[pixel] = i + 1;
                                if (depth < depths[pixel] - 1e-6)
                                {
                                    (depths[pixel], nearest[pixel]) = (depth, i + 1);
                                }
                            });
                        }
                    }

                    CollectionAssert.AreEqual(nearest, drawn, $"{elevation} {rotation} {isRightAngle}");
                    CollectionAssert.AreEquivalent(Enumerable.Range(0, 9).ToArray(), order);
                }
            }
        }
    }

    [TestMethod]
    public void GetOrder_EqualDepths_KeepTheirOrder()
    {
        ChartTestDeck.AssertItems("2|0|1|3", FaceOrdering.GetOrder([1, 1 + 1e-12, 5, 0]));
    }

    // The middles of the pixels inside of a convex polygon, with the reciprocal of the depth, which is linear in the picture; without perspective the depth itself is.
    private static void Fill(ChartProjection projection, SolidFace face, Action<int, double> set)
    {
        for (int i = 1; i + 1 < face.Points.Length; i++)
        {
            (ScenePoint a, ScenePoint b, ScenePoint c) = (face.Points[0], face.Points[i], face.Points[i + 1]);
            (ChartPlace p, ChartPlace q, ChartPlace r) = (projection.Project(a), projection.Project(b), projection.Project(c));
            double area = Cross(p, q, r);
            if (Math.Abs(area) < 1e-9)
            {
                continue;
            }

            for (int pixel = 0; pixel < Size * Size; pixel++)
            {
                var at = new ChartPlace((pixel % Size) + 0.5, (pixel / Size) + 0.5);
                (double u, double v, double w) = (Cross(at, q, r) / area, Cross(p, at, r) / area, Cross(p, q, at) / area);
                if (u > 1e-6 && v > 1e-6 && w > 1e-6)
                {
                    set(pixel, projection.View.IsRightAngle ? (u * Depth(a)) + (v * Depth(b)) + (w * Depth(c)) : -((u / Depth(a)) + (v / Depth(b)) + (w / Depth(c))));
                }
            }
        }

        // The distance from the camera along the view.
        double Depth(ScenePoint point)
        {
            return projection.View.IsRightAngle ? projection.GetDepth(point) : projection.GetDepth(point) - projection.GetDepth(point + projection.ToCamera(point));
        }

        static double Cross(ChartPlace a, ChartPlace b, ChartPlace c)
        {
            return ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        }
    }
}
