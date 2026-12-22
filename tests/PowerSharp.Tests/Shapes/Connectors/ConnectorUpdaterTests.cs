// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.Connectors.ConnectorPictures;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Connectors;

/// <summary>
/// Tests of what glued connectors do when their shapes change (T09.11.07, FR-SHP-184, FR-SHP-186). The scene is that of <c>corpus/shapes/connectors/Measure-Follow.ps1</c>: an elbow connector from the right side of a to the left side of b
/// whose bend was moved to 25 %, and a third shape c; the expected frames, flips and adjust values are those that PowerPoint 16.0 build 20625 wrote after the same change.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-184")]
[Requirement("FR-SHP-186")]
public sealed class ConnectorUpdaterTests
{
    private const string Elbow = "bentConnector3";

    [TestMethod]
    [DataRow("rotate b 90", "bentConnector2", 340, 235, 210, 80, 0, false, false, new long[0])]
    [DataRow("rotate b 30", Elbow, 340, 235, 166.7, 105, 0, false, false, new long[] { 50_000 })]
    [DataRow("resize b", Elbow, 340, 235, 160, 130, 0, false, false, new long[] { 50_000 })]
    [DataRow("move a and b", Elbow, 370, 235, 160, 130, 0, false, false, new long[] { 50_000 })]
    [DataRow("flip b", Elbow, 340, 235, 260, 130, 0, false, false, new long[] { 106_923 })]
    [DataRow("group a and the connector, move b", Elbow, 340, 145, 160, 90, 0, false, true, new long[] { 50_000 })]
    [DataRow("group a c, move", Elbow, 380, 235, 120, 130, 0, false, false, new long[] { 50_000 })]
    [DataRow("group a c, widen", Elbow, 396, 235, 104, 130, 0, false, false, new long[] { 50_000 })]
    [DataRow("group a c, rotate 90", "bentConnector2", 285, 150, 60, 370, 16_200_000, true, false, new long[0])]
    [DataRow("group a c", Elbow, 340, 235, 160, 130, 0, false, false, new long[] { 25_000 })]
    [DataRow("group and ungroup a c", Elbow, 340, 235, 160, 130, 0, false, false, new long[] { 25_000 })]
    [DataRow("group and ungroup all", Elbow, 340, 235, 160, 130, 0, false, false, new long[] { 25_000 })]
    [DataRow("group all, move", Elbow, 390, 235, 160, 130, 0, false, false, new long[] { 25_000 })]
    [DataRow("group all, widen", Elbow, 410, 235, 240, 130, 0, false, false, new long[] { 25_000 })]
    [DataRow("remove b", Elbow, 340, 235, 160, 130, 0, false, false, new long[] { 25_000 })]
    [DataRow("straight, move b", "straightConnector1", 340, 145, 160, 90, 0, false, true, new long[0])]
    [DataRow("straight, move b left", "straightConnector1", 20, 235, 320, 130, 0, true, false, new long[0])]
    public void TheConnector_FollowsAsInPowerPoint(string change, string preset, double x, double y, double width, double height, int rotation, bool flipH, bool flipV, long[] adjust)
    {
        var scene = new Scene(
            change == "flip b" ? PresetShape.RightTriangle : PresetShape.Rectangle,
            change.StartsWith("straight", StringComparison.Ordinal));

        scene.Do(change);

        (double X, double Y)[] expected = ConnectorPictures.Vertices(preset, adjust, x * Point, y * Point, width * Point, height * Point, rotation, flipH, flipV);
        Assert.AreEqual(preset, Token(scene.Connector));
        CollectionAssert.AreEqual(adjust, Adjustments(scene.Connector));
        AssertSame(expected, ConnectorPictures.Vertices(scene.Connector), 700, change);
        Assert.AreEqual(change == "remove b" ? null : new ConnectionEnd(scene.B.Id, 1), scene.Connector.End);
        Assert.AreEqual(new ConnectionEnd(scene.A.Id, 3), scene.Connector.Start);
    }

    // PowerPoint, driven through its object model, leaves the end where the site was; here it stays on the site, and the bend stays where the user put it.
    [TestMethod]
    public void AnAdjustValueThatMovesTheSite_TakesTheEndAlong_AndKeepsTheBend()
    {
        var scene = new Scene(PresetShape.Triangle);

        scene.Do("adjust b");

        // The left site of the triangle, 100 by 90 points at (500, 320), is halfway to its apex at 10 % of the width.
        CollectionAssert.AreEqual(new long[] { 25_000 }, Adjustments(scene.Connector));
        AssertSame(
            [(340 * Point, 235 * Point), (381.25 * Point, 235 * Point), (381.25 * Point, 365 * Point), (505 * Point, 365 * Point)],
            ConnectorPictures.Vertices(scene.Connector),
            1,
            "route");
    }

    [TestMethod]
    [DataRow("rotate b 30")]
    [DataRow("resize b")]
    [DataRow("adjust b")]
    [DataRow("move b")]
    public void ShapeAndConnector_AreOneUndoStep(string change)
    {
        var scene = new Scene(change == "adjust b" ? PresetShape.Triangle : PresetShape.Rectangle, isStraight: false);
        (double X, double Y)[] before = ConnectorPictures.Vertices(scene.Connector);

        ShapeEdits.AssertOneReversibleStep(
            scene.Deck,
            () => scene.Do(change),
            () => Assert.IsTrue(change == "resize b" ? Adjustments(scene.Connector)[0] == 50_000 : Difference(before, ConnectorPictures.Vertices(scene.Connector)) > 1000));
    }

    [TestMethod]
    [DataRow(ConnectorUpdate.FollowEndpoints, 3, 1, 460)]
    [DataRow(ConnectorUpdate.Reroute, 0, 2, 270)]
    [DataRow(ConnectorUpdate.None, 3, 1, 340)]
    public void TheSetting_DecidesWhetherConnectorsFollow(ConnectorUpdate update, int startSite, int endSite, double startX)
    {
        var scene = new Scene();
        scene.Deck.Presentation.ConnectorUpdate = update;

        // Above a; with the setting None the connector stays at the right side of a, where it was.
        scene.B.Transform = Moved(220, 20);
        if (update == ConnectorUpdate.FollowEndpoints)
        {
            scene.A.Transform = Moved(320, 200);
        }

        Assert.AreEqual((startSite, endSite), (scene.Connector.Start!.Value.SiteIndex, scene.Connector.End!.Value.SiteIndex));
        
        // A vertical connector is in the middle of a frame that is a point wide.
        Assert.AreEqual(startX * Point, ConnectorPictures.Vertices(scene.Connector)[0].X, update == ConnectorUpdate.Reroute ? 6351 : 1);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scene.Deck.Presentation.ConnectorUpdate = (ConnectorUpdate)9);
    }

    [TestMethod]
    public void MovesInOneBatch_RouteTheConnectorOnce_AtTheEnd()
    {
        var scene = new Scene();
        using (ChangeBatch.Begin(scene.Deck.Slide.Shapes))
        {
            scene.A.Transform = Moved(100, 100);
            scene.B.Transform = Moved(600, 200);
            Assert.AreEqual(340.0 * Point, ConnectorPictures.Vertices(scene.Connector)[0].X, 1, "Not before the end of the batch.");
        }

        AssertSame(
            [(240 * Point, 135 * Point), (420 * Point, 135 * Point), (420 * Point, 245 * Point), (600 * Point, 245 * Point)],
            ConnectorPictures.Vertices(scene.Connector),
            5,
            "route");
    }

    [TestMethod]
    public void AnEndThatIsGluedElsewhereInTheBatch_IsNotMoved()
    {
        var scene = new Scene();
        using (ChangeBatch.Begin(scene.Deck.Slide.Shapes))
        {
            scene.B.Transform = Moved(600, 200);
            scene.Connector.End = new ConnectionEnd(scene.C.Id, 0);
        }

        Assert.AreEqual(500.0 * Point, ConnectorPictures.Vertices(scene.Connector)[^1].X, 1);
    }

    [TestMethod]
    public void MovingOtherShapesOrTheConnectorItself_LeavesTheConnectorAlone()
    {
        var scene = new Scene();
        (double X, double Y)[] before = ConnectorPictures.Vertices(scene.Connector);

        scene.C.Transform = Moved(0, 0);
        AssertSame(before, ConnectorPictures.Vertices(scene.Connector), 0, "another shape");

        scene.Connector.Transform = Moved(350, 245);
        AssertSame([.. before.Select(static p => (p.X + (10 * Point), p.Y + (10 * Point)))], ConnectorPictures.Vertices(scene.Connector), 1, "the connector");
    }

    [TestMethod]
    public void ACustomGeometry_AndAMoveToTheEdgeOfTheCoordinates_LeaveTheConnectorAlone()
    {
        var scene = new Scene();
        DeclaredTransform? before = scene.Connector.Transform;
        scene.B.Transform = new DeclaredTransform(At(Length.MaxCoordinate.Emu, Length.MinCoordinate.Emu), null, null, null, null);
        Assert.AreEqual(before, scene.Connector.Transform, "No frame reaches from a to b.");

        scene.Connector.Geometry = new CustomGeometryBuilder().BeginPath().MoveTo(Length.Zero, Length.Zero).LineTo(new Length(10), new Length(10)).Build();
        scene.B.Transform = Moved(10, 10);
        Assert.AreEqual(before, scene.Connector.Transform);
    }

    [TestMethod]
    public void ACloneOfAGroup_CarriesItsConnectorAlong()
    {
        var scene = new Scene();
        GroupShape group = scene.Deck.Slide.Shapes.Group([scene.A, scene.B, scene.Connector]);

        GroupShape clone = scene.Deck.Slide.Shapes.Shapes.InsertClone(0, group, At(0, 0));

        Connector copy = clone.Shapes.OfType<Connector>().Single();
        CollectionAssert.AreEqual(new long[] { 25_000 }, Adjustments(copy));
        Assert.AreEqual(clone.Shapes[0].Id, copy.Start!.Value.ShapeId);
        ResolvedEnd site = ConnectionResolver.Resolve(clone.Shapes[0], 3)!.Value;
        Assert.AreEqual(site.X, ConnectorPictures.Vertices(copy)[0].X, 1);
    }

    private static DeclaredTransform Moved(double x, double y)
    {
        return new DeclaredTransform(At(Emu(x), Emu(y)), null, null, null, null);
    }

    private sealed class Scene
    {
        public Scene(PresetShape end = PresetShape.Rectangle, bool isStraight = false)
        {
            ShapeCollection shapes = Deck.Slide.Shapes.Shapes;
            A = AddShape(shapes, 200, 200, 140, 70);
            B = AddShape(shapes, 500, 320, 100, 90, end);
            C = AddShape(shapes, 60, 60, 50, 50);
            Connector = shapes.AddLine(At(0, 0), At(100, 100));
            Connector.Start = new ConnectionEnd(A.Id, 3);
            Connector.End = new ConnectionEnd(B.Id, 1);
            Connector.Geometry = PresetGeometry.Create(isStraight ? PresetShape.StraightConnector1 : PresetShape.BentConnector3);
            (ResolvedEnd from, ResolvedEnd to) = ConnectionResolver.Resolve(Connector);
            ConnectorRouter.Apply(Connector, ConnectorRouter.Route(from, to, isStraight ? ConnectorRouting.Straight : ConnectorRouting.Elbow));
            if (!isStraight)
            {
                Connector.Geometry = ((PresetGeometry)Connector.Geometry).WithAdjustment("adj1", 25_000);
            }
        }

        public ShapeDeck Deck { get; } = new();

        public AutoShape A { get; }

        public AutoShape B { get; }

        public AutoShape C { get; }

        public Connector Connector { get; }

        public void Do(string change)
        {
            ShapeTree tree = Deck.Slide.Shapes;
            switch (change)
            {
                case "rotate b 90":
                    B.Transform = new DeclaredTransform(null, null, Degrees(90), null, null);
                    break;
                case "rotate b 30":
                    B.Transform = new DeclaredTransform(null, null, Degrees(30), null, null);
                    break;
                case "resize b":
                    B.Transform = new DeclaredTransform(null, Sized(Emu(200), Emu(90)), null, null, null);
                    break;
                case "flip b":
                    B.Transform = new DeclaredTransform(null, null, null, true, null);
                    break;
                case "adjust b":
                    B.Geometry = ((PresetGeometry)B.Geometry!).WithAdjustment("adj", 10_000);
                    break;
                case "move b" or "straight, move b":
                    B.Transform = Moved(500, 100);
                    break;
                case "straight, move b left":
                    B.Transform = Moved(20, 320);
                    break;
                case "move a and b":
                    A.Transform = Moved(230, 200);
                    B.Transform = Moved(530, 320);
                    break;
                case "remove b":
                    _ = tree.Shapes.Remove(B);
                    break;
                case "group a and the connector, move b":
                    _ = tree.Group([A, Connector]);
                    B.Transform = Moved(500, 100);
                    break;
                case "group a c":
                    _ = tree.Group([A, C]);
                    break;
                case "group and ungroup a c":
                    _ = tree.Ungroup(tree.Group([A, C]));
                    break;
                case "group and ungroup all":
                    _ = tree.Ungroup(tree.Group([A, B, Connector]));
                    break;
                case "group a c, move":
                    tree.Group([A, C]).FrameTransform = Moved(100, 60);
                    break;
                case "group a c, widen":
                    tree.Group([A, C]).FrameTransform = new DeclaredTransform(null, Sized(Emu(336), Emu(210)), null, null, null);
                    break;
                case "group a c, rotate 90":
                    tree.Group([A, C]).FrameTransform = new DeclaredTransform(null, null, Degrees(90), null, null);
                    break;
                case "group all, move":
                    tree.Group([A, B, Connector]).FrameTransform = Moved(250, 200);
                    break;
                case "group all, widen":
                    tree.Group([A, B, Connector]).FrameTransform = new DeclaredTransform(null, Sized(Emu(600), Emu(210)), null, null, null);
                    break;
                default:
                    throw new InvalidOperationException(change);
            }
        }
    }
}
