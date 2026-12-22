// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.Connectors.ConnectorPictures;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Connectors;

/// <summary>
/// Tests of <see cref="Connector.Reroute"/> (T09.11.06, FR-SHP-185, IR-SHP-010, TR-SHP-006), and the comparison of all routes with the 1,722 connectors that PowerPoint 16.0 build 20625 made (<c>corpus/shapes/connectors</c>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-185")]
[Requirement("IR-SHP-010")]
[Requirement("TR-SHP-006")]
public sealed class RerouterTests
{
    private static readonly IReadOnlyList<MeasuredConnector> s_measured = LoadMeasured();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Reroute_AgreesWithPowerPoint()
    {
        int cases = 0;
        int sites = 0;
        int pictures = 0;
        foreach (MeasuredConnector measured in s_measured.Where(static m => m.Operation == "reroute"))
        {
            Connector connector = Make(measured);
            connector.Reroute();

            cases++;
            Assert.AreEqual(measured.Routing, ConnectorRouter.GetRouting(connector.Geometry));
            bool sameSites = connector.Start!.Value.SiteIndex == measured.MeasuredStart && connector.End!.Value.SiteIndex == measured.MeasuredEnd;
            sites += sameSites ? 1 : 0;
            if (sameSites && Token(connector) == measured.Preset && Difference(measured.Vertices, Vertices(connector)) <= Tolerance(measured))
            {
                pictures++;
            }
            else
            {
                TestContext.WriteLine("{0}: {1} to {2}, {3}", measured.Text, connector.Start.Value.SiteIndex, connector.End!.Value.SiteIndex, Show(Vertices(connector)));
            }
        }

        TestContext.WriteLine("{0} cases: {1} with the same sites, {2} with the same picture", cases, sites, pictures);
        Assert.IsGreaterThanOrEqualTo(200, cases);
        Assert.IsGreaterThanOrEqualTo(cases * 0.98, sites, "sites");
        Assert.IsGreaterThanOrEqualTo(cases * 0.97, pictures, "pictures");
    }

    [TestMethod]
    [DataRow("sides", 1.0)]
    [DataRow("gaps", 1.0)]
    [DataRow("curved", 1.0)]
    [DataRow("turned", 1.0)]
    [DataRow("free", 0.99, DisplayName = "free: PowerPoint moved one free end by half a point, so that it is not in line with the site")]
    [DataRow("moved", 1.0)]
    [DataRow("rects", 1.0)]
    [DataRow("inline", 1.0)]
    [DataRow("shapes", 0.98)]
    public void RoutesBetweenGivenSites_AgreeWithPowerPoint(string set, double least)
    {
        int cases = 0;
        int same = 0;
        foreach (MeasuredConnector measured in s_measured.Where(m => m.Set == set))
        {
            Connector connector = Make(measured);
            if (measured.MovedTo is { } to)
            {
                Shape moved = connector.Tree!.FindById(connector.End!.Value.ShapeId)!;
                moved.Transform = new DeclaredTransform(At(Emu(to[0] - (measured.EndShape![3] / 2)), Emu(to[1] - (measured.EndShape[4] / 2))), null, null, null, null);
            }
            else
            {
                (ResolvedEnd start, ResolvedEnd end) = ConnectionResolver.Resolve(connector);
                ConnectorRouter.Apply(connector, ConnectorRouter.Route(start, end, measured.Routing));
            }

            cases++;
            if (Token(connector) == measured.Preset && Difference(measured.Vertices, Vertices(connector)) <= Tolerance(measured))
            {
                same++;
            }
            else
            {
                TestContext.WriteLine("{0}: PowerPoint {1}, got {2}", measured.Text, Show(measured.Vertices), Show(Vertices(connector)));
            }
        }

        TestContext.WriteLine("{0}: {1} of {2}", set, same, cases);
        Assert.IsGreaterThan(0, cases);
        Assert.IsGreaterThanOrEqualTo(cases * least, same, set);
    }

    [TestMethod]
    public void TheFirstSites_WinATie()
    {
        ResolvedEnd[] starts = [Site(0, 0), Site(0, 10), Site(0, 20)];
        ResolvedEnd[] ends = [Site(100, 20), Site(100, 10), Site(100, 0)];

        Assert.AreEqual((0, 2), Rerouter.FindNearest(starts, ends, isSameShape: false));
        Assert.AreEqual((0, 1), Rerouter.FindNearest(starts, starts, isSameShape: true), "A site is not joined to itself.");

        static ResolvedEnd Site(double x, double y)
        {
            return End(x * Point, y * Point, RouteSide.Right, 0, 0, 0, 0);
        }
    }

    [TestMethod]
    public void AFreeEnd_KeepsItsPoint()
    {
        var deck = new ShapeDeck();
        ShapeCollection shapes = deck.Slide.Shapes.Shapes;
        AutoShape box = AddShape(shapes, 100, 100, 100, 50);
        Connector connector = shapes.AddLine(At(0, 0), At(Emu(400), Emu(110)));
        connector.Start = new ConnectionEnd(box.Id, 0);

        connector.Reroute(new RerouteOptions { Routing = ConnectorRouting.Elbow });

        Assert.AreEqual(new ConnectionEnd(box.Id, 3), connector.Start);
        Assert.IsNull(connector.End);
        Assert.AreEqual("bentConnector3", Token(connector));
        AssertSame([(200 * Point, 125 * Point), (300 * Point, 125 * Point), (300 * Point, 110 * Point), (400 * Point, 110 * Point)], Vertices(connector), 3, "route");
    }

    [TestMethod]
    public void AnEndWithoutItsShape_IsReportedKeptAndTreatedAsFree()
    {
        var deck = new ShapeDeck();
        ShapeCollection shapes = deck.Slide.Shapes.Shapes;
        AutoShape box = AddShape(shapes, 100, 100, 100, 50);
        Connector connector = shapes.AddLine(At(0, 0), At(Emu(150), Emu(400)));
        connector.SetEndsAsRead(new ConnectionEnd(box.Id, 0), new ConnectionEnd(999, 3));

        connector.Reroute();

        Assert.AreEqual(new ConnectionEnd(box.Id, 2), connector.Start);
        Assert.AreEqual(new ConnectionEnd(999, 3), connector.End);
        AssertSame([(150 * Point, 150 * Point), (150 * Point, 400 * Point)], Vertices(connector), 1, "route");
        Assert.AreEqual("PS0908", deck.Sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void AConnectorWithoutAnAttachedEnd_StaysAsItIs()
    {
        var deck = new ShapeDeck();
        Connector connector = deck.Slide.Shapes.Shapes.AddLine(At(0, 0), At(500, 400));
        long version = deck.Presentation.Version;

        connector.Reroute(new RerouteOptions { Routing = ConnectorRouting.Curved });

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual("line", Token(connector));
    }

    [TestMethod]
    public void ItIsOneUndoStep_AndKeepsTheKindUnlessAskedOtherwise()
    {
        var deck = new ShapeDeck();
        ShapeCollection shapes = deck.Slide.Shapes.Shapes;
        AutoShape a = AddShape(shapes, 100, 100, 100, 50);
        AutoShape b = AddShape(shapes, 400, 300, 100, 50);
        Connector connector = ShapeEdits.Glue(shapes, a, b);
        connector.Geometry = PresetGeometry.Create(PresetShape.CurvedConnector3);

        ShapeEdits.AssertOneReversibleStep(deck, () => connector.Reroute(), () =>
        {
            Assert.AreEqual("curvedConnector3", Token(connector));
            Assert.AreEqual((3, 1), (connector.Start!.Value.SiteIndex, connector.End!.Value.SiteIndex));
        });

        connector.Reroute(new RerouteOptions { Routing = ConnectorRouting.Straight });
        Assert.AreEqual("straightConnector1", Token(connector));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new RerouteOptions { Routing = (ConnectorRouting)7 });
    }

    [TestMethod]
    public void AConnectorInATurnedGroup_ReachesTheSitesOnTheSlide()
    {
        var deck = new ShapeDeck();
        ShapeCollection shapes = deck.Slide.Shapes.Shapes;
        GroupShape group = ShapeEdits.AddGroup(shapes, new DeclaredGroupTransform(At(1_000_000, 500_000), Sized(4_000_000, 2_000_000), At(0, 0), Sized(2_000_000, 2_000_000), Degrees(90), null, null));
        AutoShape a = ShapeEdits.AddBox(group.Shapes, "a", Full(100_000, 100_000, 400_000, 300_000));
        AutoShape b = AddShape(shapes, 500, 300, 100, 50);
        Connector connector = ShapeEdits.Glue(group.Shapes, a, b);
        connector.Geometry = PresetGeometry.Create(PresetShape.BentConnector3);

        connector.Reroute();

        ResolvedEnd from = ConnectionResolver.Resolve(a, connector.Start!.Value.SiteIndex)!.Value;
        ResolvedEnd to = ConnectionResolver.Resolve(b, connector.End!.Value.SiteIndex)!.Value;
        (double X, double Y)[] vertices = Vertices(connector);
        AssertSame([(from.X, from.Y), (to.X, to.Y)], [vertices[0], vertices[^1]], 3, "ends");
        AssertSame(ElbowTopology.Route(from, to).Points, vertices, 60, "route");
    }

    // A frame is at least a point high and wide: the ends of a flat connector are half a point off in ours and up to a point, to one side, in those of PowerPoint. Else the adjust values of both sides are whole 100,000ths.
    private static double Tolerance(MeasuredConnector measured)
    {
        (double X, double Y) a = measured.Vertices[0];
        (double X, double Y) b = measured.Vertices[^1];
        return Math.Min(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) <= 12_701 ? 19_100 : 200;
    }

    private static Connector Make(MeasuredConnector measured)
    {
        ShapeCollection shapes = new ShapeDeck().Slide.Shapes.Shapes;
        AutoShape a = MeasuredConnector.Add(shapes, measured.StartShape);
        var start = new ConnectionEnd(a.Id, measured.StartSite);
        Connector connector;
        if (measured.FreePoint is { } free)
        {
            Point2D point = At(Emu(free[0]), Emu(free[1]));
            bool isStart = measured.Operation == "freestart";
            connector = isStart ? shapes.AddLine(point, At(0, 0)) : shapes.AddLine(At(0, 0), point);
            connector.SetEndsAsRead(isStart ? null : start, isStart ? start : null);
            return connector;
        }

        AutoShape b = MeasuredConnector.Add(shapes, measured.EndShape!);
        connector = shapes.AddLine(At(0, 0), At(100, 100));
        connector.Start = start;
        connector.End = new ConnectionEnd(b.Id, measured.EndSite);
        connector.Geometry = PresetGeometry.Create(measured.Kind switch
        {
            "elbow" => PresetShape.BentConnector3,
            "curved" => PresetShape.CurvedConnector3,
            _ => PresetShape.StraightConnector1,
        });
        return connector;
    }
}
