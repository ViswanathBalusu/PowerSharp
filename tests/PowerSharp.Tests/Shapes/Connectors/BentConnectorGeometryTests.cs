// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.Connectors.ConnectorPictures;

namespace PowerSharp.Tests.Shapes.Connectors;

/// <summary>Tests of <see cref="BentConnectorGeometry"/> (T09.11.04, FR-SHP-187): the preset that it makes is evaluated and its vertices are compared with the route it was made of.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-187")]
public sealed class BentConnectorGeometryTests
{
    // Spans of 100,000 EMU and corners on whole EMU make every adjust value exact, so that only the frame can be off.
    public static IEnumerable<object[]> Routes()
    {
        int number = 0;
        foreach (RouteSide side in Enum.GetValues<RouteSide>())
        {
            foreach ((int x, int y) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) })
            {
                for (int corners = 1; corners <= 4; corners++)
                {
                    yield return [number++, (int)side, x * 100_000.0, y * 100_000.0, corners];
                }
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(Routes))]
    public void TheEvaluatedPreset_PassesThroughEveryVertexOfTheRoute(int number, int side, double spanX, double spanY, int corners)
    {
        (double X, double Y) start = (500_000 + number, 400_000 - number);
        (double X, double Y)[] points = Route(start, (start.X + spanX, start.Y + spanY), side % 2 == 0, corners);

        RoutedConnector routed = BentConnectorGeometry.Create(new ElbowRoute((RouteSide)side, points));

        Assert.AreEqual("bentConnector" + (corners + 1), routed.Geometry.Token);
        ShapeFrame frame = routed.Pose.ToFrameIn(null);
        Assert.AreEqual(side % 2 == 0 ? Angle.Zero : Angle.Quarter, frame.Rotation);
        AssertSame(points, Evaluate(routed.Geometry, frame), 1.0, "route " + number);
    }

    [TestMethod]
    public void AnAdjustValue_IsWithinHalfAStepOnALongConnector()
    {
        (double X, double Y)[] points = Route((0, 0), (9_123_457, 4_567_891), isHorizontal: false, 4);

        RoutedConnector routed = BentConnectorGeometry.Create(new ElbowRoute(RouteSide.Bottom, points));

        AssertSame(points, Evaluate(routed.Geometry, routed.Pose.ToFrameIn(null)), (9_123_457 / 200_000.0) + 1, "long");
    }

    [TestMethod]
    [DataRow(0, 100_000.0, 0.0, DisplayName = "no height")]
    [DataRow(1, 0.0, 100_000.0, DisplayName = "no width")]
    [DataRow(0, 0.0, 0.0, DisplayName = "one point")]
    public void ASpanWithoutExtent_GetsTheMinimum_AndTheEndsAreUpToHalfOfItOff(int side, double spanX, double spanY)
    {
        (double X, double Y)[] points = Route((300_000, 300_000), (300_000 + spanX, 300_000 + spanY), side == 0, 4);

        RoutedConnector routed = BentConnectorGeometry.Create(new ElbowRoute((RouteSide)side, points));

        ShapeFrame frame = routed.Pose.ToFrameIn(null);
        Assert.IsGreaterThanOrEqualTo(12_700, frame.Width.Emu);
        Assert.AreEqual(12_700, frame.Height.Emu);
        AssertSame(points, Evaluate(routed.Geometry, frame), 6_351, "flat");
    }

    [TestMethod]
    public void AConnectorOfTheChapter_HasItsFrameAndAdjustValue()
    {
        // Down from (0, 0) to y = 53 points, across to x = -250 and up to y = -170: PowerPoint wrote the frame -210, -210 with 170 by 250 points, a quarter turn, flipH and -10,588 for the same connector 35 points lower.
        (double X, double Y)[] points = [(0, 0), (0, 18 * Point), (-250 * Point, 18 * Point), (-250 * Point, -170 * Point)];

        RoutedConnector routed = BentConnectorGeometry.Create(new ElbowRoute(RouteSide.Bottom, points));

        Assert.AreEqual(new ShapeFrame(new Length(-210 * Point), new Length(-210 * Point), new Length(170 * Point), new Length(250 * Point), Angle.Quarter, true, false), routed.Pose.ToFrameIn(null));
        Assert.AreEqual(-10_588, routed.Geometry.GetAdjustment("adj1"));
    }

    internal static (double X, double Y)[] Route((double X, double Y) from, (double X, double Y) to, bool isHorizontal, int corners)
    {
        // Lines at a quarter, beyond the end and before the start, each alternately an x and a y.
        double x1 = from.X + ((to.X - from.X) * 0.25);
        double y1 = from.Y + ((to.Y - from.Y) * 0.25);
        double x2 = to.X + ((to.X - from.X) * 0.5) + 700;
        double y2 = to.Y + ((to.Y - from.Y) * 0.5) + 700;
        double x3 = from.X - ((to.X - from.X) * 0.125) - 300;
        double y3 = from.Y - ((to.Y - from.Y) * 0.125) - 300;
        return (corners, isHorizontal) switch
        {
            (1, true) => [from, (to.X, from.Y), to],
            (1, false) => [from, (from.X, to.Y), to],
            (2, true) => [from, (x1, from.Y), (x1, to.Y), to],
            (2, false) => [from, (from.X, y1), (to.X, y1), to],
            (3, true) => [from, (x1, from.Y), (x1, y2), (to.X, y2), to],
            (3, false) => [from, (from.X, y1), (x2, y1), (x2, to.Y), to],
            (_, true) => [from, (x1, from.Y), (x1, y2), (x3, y2), (x3, to.Y), to],
            (_, false) => [from, (from.X, y1), (x2, y1), (x2, y3), (to.X, y3), to],
        };
    }

    // The path of the evaluated preset, placed with the transform of the frame.
    private static (double X, double Y)[] Evaluate(PresetGeometry geometry, ShapeFrame frame)
    {
        EvaluatedPath path = GeometryEvaluator.Evaluate(geometry, frame.Width, frame.Height).Paths.Single();
        ShapeTransform transform = TransformComposer.Place(frame);
        return [.. path.Segments.Select(segment => transform.TransformPoint(segment.X1, segment.Y1))];
    }
}
