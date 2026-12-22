// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.Connectors.ConnectorPictures;

namespace PowerSharp.Tests.Shapes.Connectors;

/// <summary>Tests of <see cref="CurvedConnectorGeometry"/> (T09.11.05, FR-SHP-191): the curves start and end at the ends of the route, along its first and last segment.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-191")]
public sealed class CurvedConnectorTests
{
    [TestMethod]
    [DataRow(1, 0)]
    [DataRow(1, 1)]
    [DataRow(2, 0)]
    [DataRow(2, 1)]
    [DataRow(3, 0)]
    [DataRow(3, 1)]
    [DataRow(4, 0)]
    [DataRow(4, 1)]
    public void EndPointsAndTangents_AreThoseOfTheRoute(int corners, int side)
    {
        (double X, double Y)[] points = BentConnectorGeometryTests.Route((500_000, 400_000), (900_000, 200_000), side == 0, corners);
        var route = new ElbowRoute((RouteSide)side, points);

        RoutedConnector curved = CurvedConnectorGeometry.Create(route);

        RoutedConnector bent = BentConnectorGeometry.Create(route);
        Assert.AreEqual("curvedConnector" + (corners + 1), curved.Geometry.Token);
        Assert.AreEqual(bent.Pose, curved.Pose);
        CollectionAssert.AreEqual(bent.Geometry.Adjustments.ToArray(), curved.Geometry.Adjustments.ToArray());

        ShapeFrame frame = curved.Pose.ToFrameIn(null);
        ShapeTransform transform = TransformComposer.Place(frame);
        IReadOnlyList<EvaluatedSegment> segments = GeometryEvaluator.Evaluate(curved.Geometry, frame.Width, frame.Height).Paths.Single().Segments;
        Assert.IsTrue(segments.Skip(1).All(static segment => segment.Kind == SegmentKind.CubicTo));
        EvaluatedSegment last = segments[^1];
        (double X, double Y) start = transform.TransformPoint(segments[0].X1, segments[0].Y1);
        (double X, double Y) afterStart = transform.TransformPoint(segments[1].X1, segments[1].Y1);
        (double X, double Y) beforeEnd = transform.TransformPoint(last.X2, last.Y2);
        (double X, double Y) end = transform.TransformPoint(last.X3, last.Y3);
        AssertSame([points[0], points[^1]], [start, end], 1, "ends");
        AssertAlong(points[0], points[1], start, afterStart, "start");
        AssertAlong(points[^2], points[^1], beforeEnd, end, "end");
    }

    private static void AssertAlong((double X, double Y) from, (double X, double Y) to, (double X, double Y) a, (double X, double Y) b, string message)
    {
        double length = Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));
        double tangent = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
        Assert.IsGreaterThan(0.0, tangent, message);
        double cosine = (((to.X - from.X) * (b.X - a.X)) + ((to.Y - from.Y) * (b.Y - a.Y))) / (length * tangent);
        Assert.AreEqual(1.0, cosine, 1e-6, message);
    }
}
