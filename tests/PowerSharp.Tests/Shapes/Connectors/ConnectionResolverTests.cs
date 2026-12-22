// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Connectors;

/// <summary>
/// Tests of <see cref="ConnectionResolver"/> (T09.11.01, FR-SHP-181, FR-SHP-182, FR-SHP-188). The sites of a rectangle are the middles of the top, left, bottom and right side in this order, with the outward directions up, left, down
/// and right (presetShapeDefinitions of ECMA-376 Part 1); the places on the slide are worked out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-180")]
[Requirement("FR-SHP-181")]
[Requirement("FR-SHP-182")]
[Requirement("FR-SHP-188")]
public sealed class ConnectionResolverTests
{
    private static AutoShape AddBox(ShapeCollection shapes, DeclaredTransform transform)
    {
        return ShapeEdits.AddBox(shapes, "box", transform);
    }

    private static void AssertSite(Shape target, int site, double x, double y, double degrees, string message)
    {
        ResolvedEnd end = ConnectionResolver.Resolve(target, site)!.Value;
        Assert.AreEqual(x, end.X, 0.01, message + ": x");
        Assert.AreEqual(y, end.Y, 0.01, message + ": y");
        Assert.AreEqual(Math.Cos(degrees * Math.PI / 180), Math.Cos(end.Angle), 1e-9, message + ": direction x");
        Assert.AreEqual(Math.Sin(degrees * Math.PI / 180), Math.Sin(end.Angle), 1e-9, message + ": direction y");
        Assert.IsTrue(end.IsAttached);
    }

    // The box is 400 by 200 at (1000, 1000), so its center is (1200, 1100).
    [TestMethod]
    [DataRow(0, false, false, 1200, 1000, 270, 1400, 1100, 0, DisplayName = "upright")]
    [DataRow(0, true, false, 1200, 1000, 270, 1000, 1100, 180, DisplayName = "flipped horizontally")]
    [DataRow(0, false, true, 1200, 1200, 90, 1400, 1100, 0, DisplayName = "flipped vertically")]
    [DataRow(90, false, false, 1300, 1100, 0, 1200, 1300, 90, DisplayName = "a quarter turn")]
    [DataRow(90, true, false, 1300, 1100, 0, 1200, 900, 270, DisplayName = "flipped and a quarter turn")]
    [DataRow(180, false, false, 1200, 1200, 90, 1000, 1100, 180, DisplayName = "a half turn")]
    public void TheTopAndTheRightSite_FollowFlipsAndRotation(int degrees, bool flipH, bool flipV, double topX, double topY, double topDegrees, double rightX, double rightY, double rightDegrees)
    {
        var deck = new ShapeDeck();
        AutoShape box = AddBox(deck.Slide.Shapes.Shapes, Full(1000, 1000, 400, 200, degrees, flipH, flipV));

        AssertSite(box, 0, topX, topY, topDegrees, "top");
        AssertSite(box, 3, rightX, rightY, rightDegrees, "right");
    }

    [TestMethod]
    public void AnyAngle_TurnsTheSiteAndItsDirection()
    {
        var deck = new ShapeDeck();
        AutoShape box = AddBox(deck.Slide.Shapes.Shapes, Full(1000, 1000, 400, 200, 30));

        AssertSite(box, 3, 1200 + (200 * Math.Cos(Math.PI / 6)), 1100 + (200 * 0.5), 30, "right");
    }

    [TestMethod]
    public void AShapeInAGroup_IsResolvedThroughTheScaleAndTheTurnOfTheGroup()
    {
        var deck = new ShapeDeck();

        // The child space 1000 by 500 is shown twice as wide, in a box whose center is (2000, 750), turned by a quarter.
        GroupShape group = ShapeEdits.AddGroup(deck.Slide.Shapes.Shapes, new DeclaredGroupTransform(At(1000, 500), Sized(2000, 500), At(0, 0), Sized(1000, 500), Degrees(90), null, null));
        AutoShape box = AddBox(group.Shapes, Full(100, 100, 200, 100));

        // In the group the right site is at (600, 150), which is (-400, -100) from its center; the turn makes that (100, -400).
        AssertSite(box, 3, 2100, 350, 90, "right");
        Assert.IsNull(ConnectionResolver.Resolve(group, 0), "A group has no sites.");
    }

    [TestMethod]
    [DataRow(44.9, 0)]
    [DataRow(45.0, 1)]
    [DataRow(134.9, 1)]
    [DataRow(135.0, 2)]
    [DataRow(225.0, 3)]
    [DataRow(315.0, 0)]
    public void TheSide_IsTheNearestAxis_AndTheNextOneClockwiseInTheMiddle(double degrees, int side)
    {
        Assert.AreEqual((RouteSide)side, new ResolvedEnd(0, 0, degrees * Math.PI / 180, default, true).Side);
        Assert.AreEqual((RouteSide)side, new ResolvedEnd(0, 0, (degrees - 360) * Math.PI / 180, default, true).Side);
    }

    [TestMethod]
    public void MissingShapesAndSites_AreReportedAndCountAsUnattached()
    {
        var deck = new ShapeDeck();
        ShapeCollection shapes = deck.Slide.Shapes.Shapes;
        AutoShape box = AddBox(shapes, Full(1000, 1000, 400, 200));
        Connector connector = shapes.AddLine(At(10, 20), At(500, 120));
        connector.SetEndsAsRead(new ConnectionEnd(box.Id, 4), new ConnectionEnd(999, 0));

        (ResolvedEnd start, ResolvedEnd end) = ConnectionResolver.Resolve(connector);

        Assert.AreEqual((10.0, 20.0, false, RouteSide.Right), (start.X, start.Y, start.IsAttached, start.Side));
        Assert.AreEqual((500.0, 120.0, false, RouteSide.Left), (end.X, end.Y, end.IsAttached, end.Side));
        Assert.AreEqual("PS0908 PS0908", string.Join(" ", deck.Sink.Diagnostics.Select(static d => d.Code.Value)));
        Assert.AreEqual(new ConnectionEnd(box.Id, 4), connector.Start, "Kept as read.");
        Assert.AreEqual(new ConnectionEnd(999, 0), connector.End, "Kept as read.");
    }

    [TestMethod]
    public void FreeEnds_AreNotReported()
    {
        var deck = new ShapeDeck();
        Connector connector = deck.Slide.Shapes.Shapes.AddLine(At(10, 20), At(30, 500));

        (ResolvedEnd start, ResolvedEnd end) = ConnectionResolver.Resolve(connector);

        Assert.AreEqual((RouteSide.Bottom, RouteSide.Top), (start.Side, end.Side));
        Assert.AreEqual(new RouteBox(10, 20, 10, 20), start.Box);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }
}
