// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

/// <summary>T17.21.05: the outlines of region maps. All regions are made up: rectangles of whole degrees.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-140")]
public sealed class RegionMapGeometryTests
{
    private const string Cx = "http://schemas.microsoft.com/office/drawing/2014/chartex";

    // The example of the public description of the algorithm.
    [TestMethod]
    public void Decode_ExampleOfTheDescription_HasItsPoints()
    {
        List<MapPoint> points = RegionMapCache.Decode("vx1vilihnM6hR7mEl2Q")!;

        ChartTestDeck.AssertItems("35.89431,-110.72522|35.89393,-110.72578|35.89374,-110.72606|35.89337,-110.72662", points.Select(static point => string.Create(CultureInfo.InvariantCulture, $"{point.Latitude},{point.Longitude}")));
        Assert.AreEqual("vx1vilihnM6hR7mEl2Q", Encode([.. points]));
    }

    [TestMethod]
    [DataRow("vx1vilihn")]
    [DataRow("vx1 vilihnM")]
    [DataRow("---------------A")]
    [DataRow("----------B")]
    public void Decode_DamagedText_IsNull(string text)
    {
        Assert.IsNull(RegionMapCache.Decode(text));
    }

    // The numbers follow from the formulas: Mercator ln tan(45° + φ/2), Miller 1.25 ln tan(45° + 0.4 φ), Robinson's table, and Albers for parallels at 29.5° and 45.5°, whose
    // numerical example is in Snyder's manual, page 291: φ = 35°, λ = 75° W, the origin at 23° N and 96° W give x = 0.2952720 and y = 0.2416774.
    [TestMethod]
    public void Project_KnownPlaces_FollowTheFormulas()
    {
        var mercator = new MapProjection(RegionMapProjection.Automatic, -180, -60, 180, 60);
        AssertNear((Math.PI / 2, 0.881374), mercator.Project(new MapPoint(90, 45)), 1e-6);
        AssertNear((0, Math.PI), mercator.Project(new MapPoint(0, 90)), 1e-6);

        var miller = new MapProjection(RegionMapProjection.Miller, -180, -60, 180, 60);
        AssertNear((-1.3089969, 0.9536371), miller.Project(new MapPoint(-75, 50)), 1e-6);

        var robinson = new MapProjection(RegionMapProjection.Robinson, -180, -60, 180, 60);
        AssertNear((Math.PI * 0.8487 * 0.5322, -1.3523), robinson.Project(new MapPoint(180, -90)), 1e-6);
        AssertNear((0, 1.3523 * 0.093), robinson.Project(new MapPoint(0, 7.5)), 1e-6);

        // The parallels are a sixth of the 24 degrees inside of the edges.
        var albers = new MapProjection(RegionMapProjection.Albers, -121, 25.5, -71, 49.5);
        (double x, double y) = albers.Project(new MapPoint(-75, 35));
        (_, double origin) = albers.Project(new MapPoint(-96, 23));
        AssertNear((0.2952720, 0.2416774), (x, y - origin), 1e-6);

        // Parallels on both sides of the equator.
        var cylinder = new MapProjection(RegionMapProjection.Albers, -30, -30, 30, 30);
        Assert.AreEqual(cylinder.Project(new MapPoint(10, 20)).X, cylinder.Project(new MapPoint(10, 0)).X, 1e-9);
    }

    [TestMethod]
    public void GetColor_TwoAndThreeStops_AreMixed()
    {
        using var deck = new ChartTestDeck();
        Themes.EffectiveTheme theme = deck.Slide.GetEffectiveTheme();
        var black = ColorSpec.FromSrgb(0, 0, 0);
        var white = ColorSpec.FromSrgb(255, 255, 255);
        var red = ColorSpec.FromSrgb(200, 0, 0);
        var two = new RegionMapColors(new ValueColorScale(black, null, red, default, null, default), white, theme, [10, double.NaN, 30]);
        Assert.AreEqual("000000 640000 C80000 000000 C80000", List(two, 10, 20, 30, -5, 99));

        // The middle one is at a tenth of the range, and the highest at a number inside of it.
        var three = new RegionMapColors(new ValueColorScale(black, white, red, default, new ColorScalePosition(ColorScalePositionKind.Percent, 10), new ColorScalePosition(ColorScalePositionKind.Number, 60)), white, theme, [0, 100]);
        Assert.AreEqual("000000 808080 FFFFFF E48080 C80000 C80000", List(three, 0, 5, 10, 35, 60, 100));
        Assert.AreEqual("0 0.1 0.6 1", string.Join(' ', three.GetGradient().Stops.Select(static stop => (stop.Position.Units / 100_000d).ToString("0.###", CultureInfo.InvariantCulture))));

        Assert.AreEqual("C80000", List(new RegionMapColors(null, red, theme, [7]), 7));
        Assert.AreEqual(red, new RegionMapColors(null, red, theme, []).GetColor(0));

        static string List(RegionMapColors colors, params double[] values)
        {
            return string.Join(' ', values.Select(value => colors.GetColor(value).Srgb.ToHex().TrimStart('#')));
        }
    }

    // 60 by 30 degrees in the 400 by 240 points of the plot area. The width decides: 400 / (pi / 3) points for a radian, and the height is 2 asinh(tan 15 degrees) = 0.52968 radians.
    [TestMethod]
    public void LayOut_TwoSquares_FillThePlotArea()
    {
        MapRegionInput west = new(new MapRegion("w", "West", [Square(-30, -15, 0, 15)]), 0, ChartElementStyle.None, null);
        MapRegionInput east = new(new MapRegion("e", "East", [Square(0, -15, 30, 15), Square(10, -5, 20, 5)]), -1, ChartElementStyle.None, null);
        var plot = new ChartRect(50, 30, 400, 240);

        ImmutableArray<PlottedRegion> both = RegionMapGeometry.LayOut(new RegionMapOptions([west, east], RegionMapProjection.Mercator, false, false), plot);
        Assert.AreEqual("50 48.84 200 202.32", ExtendedTestChart.Text(ChartPointShape.Of(both[0].Outline).Bounds));
        Assert.AreEqual("250 48.84 200 202.32", ExtendedTestChart.Text(ChartPointShape.Of(both[1].Outline).Bounds));
        AssertNear((150, 150), (both[0].Middle.X, both[0].Middle.Y), 0.01);
        Assert.AreEqual(8, both[1].Path.Points.Length);

        // Only the region with data decides on the scale; the other one is beside the plot area.
        ImmutableArray<PlottedRegion> one = RegionMapGeometry.LayOut(new RegionMapOptions([west, east], RegionMapProjection.Mercator, true, false), plot);
        Assert.AreEqual(240, ChartPointShape.Of(one[0].Outline).Bounds.Height, 0.01);
        Assert.IsGreaterThan(350, ChartPointShape.Of(one[1].Outline).Bounds.X);

        Assert.IsEmpty(RegionMapGeometry.LayOut(new RegionMapOptions([east], RegionMapProjection.Mercator, true, false), plot));
        Assert.IsEmpty(RegionMapGeometry.LayOut(new RegionMapOptions([west with { Region = new MapRegion("p", "Point", [[default, default, default]]) }], RegionMapProjection.Mercator, true, false), plot));
    }

    // The center of a U is between its arms.
    [TestMethod]
    public void GetMiddle_BentRegion_IsInside()
    {
        Vector2[] bent = [new(0, 0), new(10, 0), new(10, 90), new(80, 90), new(80, 0), new(100, 0), new(100, 100), new(0, 100)];

        ChartPlace middle = RegionMapGeometry.GetMiddle(bent);

        Assert.AreEqual(90, middle.X, 0.01);
        Assert.IsTrue(RegionMapGeometry.Contains(bent, new ChartRect(82, 20, 16, 10)));
        Assert.IsFalse(RegionMapGeometry.Contains(bent, new ChartRect(75, 20, 20, 10)));
        Assert.IsFalse(RegionMapGeometry.Contains(bent, new ChartRect(30, 20, 20, 10)));
    }

    [TestMethod]
    public void Read_DamagedCache_IsNull()
    {
        Assert.IsNull(Read("<cx:clear xmlns:cx=\"" + Cx + "\"><cx:geo"));
        Assert.IsNull(Read("<cx:clear xmlns:cx=\"" + Cx + "\"/>"));
        Assert.IsNull(Read(Clear(("a", "A", "not a line!"))));
        Assert.IsNull(Read("<!DOCTYPE a [<!ENTITY b \"c\">]><a>&b;</a>"));
        Assert.IsNull(Read(Clear(("a", "A", Encode(Square(0, 0, 10, 10)))), 3));

        // A region above the limit is left out, and the smaller ones stay.
        RegionMapCache cache = Read(Clear(("a", "A", Encode(Square(0, 0, 10, 10)) + "," + Encode(Square(0, 0, 10, 10))), ("b", "B", "1," + Encode(Square(0, 0, 10, 10)))), 9)!;
        ChartTestDeck.AssertItems("a", cache.Regions.Select(static region => region.Id));
        Assert.HasCount(2, cache.Regions[0].Rings);
        Assert.AreEqual(4, cache.CutPoints);
    }

    // Georgia is the state, because the query of the file says so; the identifier of the data is stronger than names.
    [TestMethod]
    public void Find_Regions_ByIdQueryAndName()
    {
        RegionMapCache cache = Read(Clear(("1", "Georgia", Encode(Square(0, 0, 1, 1))), ("2", "Georgia", Encode(Square(5, 0, 6, 1))), ("3", "Spain", Encode(Square(9, 0, 10, 1)))))!;

        Assert.AreEqual("1", cache.Find(null, ["Georgia", "United States"])?.Id);
        Assert.AreEqual("2", cache.Find("2", ["Georgia", "United States"])?.Id);
        Assert.IsNull(cache.Find(null, ["Georgia"]));
        Assert.AreEqual("3", cache.Find("none", ["SPAIN"])?.Id);
        Assert.IsNull(cache.Find(null, []));
    }

    [TestMethod]
    [Requirement("RR-CHR-236")]
    public void Draw_ReadableCache_FillsTheRegions()
    {
        using var deck = new ChartTestDeck();
        Chart chart = Add(deck, RegionLabelLayout.ShowAll, ("1", "France", Encode(Square(0, 0, 30, 30))), ("2", "Spain", Encode(Square(30, 0, 60, 30))), ("3", "Portugal", Encode(Square(0, -30, 30, 0))));
        ((RegionMapSettings)chart.Series[0].Extended!).ValueColors = new ValueColorScale(ColorSpec.FromSrgb(16, 0, 0), null, ColorSpec.FromSrgb(32, 0, 0), default, null, default);

        ScenePage page = deck.Build();

        deck.Sink.AssertNone();
        string[] fills = [.. FamilyTestChart.List(page).Where(static item => item.StartsWith("fill", StringComparison.Ordinal)).Select(static item => item.Split(' ')[1])];
        ChartTestDeck.AssertItems("d9d9d9|100000|200000", fills);
        ChartTestDeck.AssertItems("France|Spain", ChartTestDeck.Texts(page));
        ChartLayout layout = deck.GetLayout(chart);
        Assert.IsTrue(layout.Series[0].Points.All(static point => point.Kind == PointGeometryKind.Region && point.Bounds.Width.ToPoints() > 50));
        Assert.IsLessThan(layout.Series[0].Points[1].Bounds.X.ToPoints(), layout.Series[0].Points[0].Bounds.X.ToPoints());
        Assert.IsFalse(layout.Notes.Any(static note => note.Kind == ChartLayoutNoteKind.MapNotDrawn));
    }

    // The name of a region is left out where it does not fit, and a label of the data takes its place.
    [TestMethod]
    [DataRow(RegionLabelLayout.None, false, "")]
    [DataRow(RegionLabelLayout.BestFitOnly, false, "France")]
    [DataRow(RegionLabelLayout.ShowAll, false, "France|Spain")]
    [DataRow(RegionLabelLayout.BestFitOnly, true, "France|2")]
    public void Draw_Names_FollowTheirLayout(RegionLabelLayout names, bool hasLabel, string expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = Add(deck, names, ("1", "France", Encode(Square(0, 0, 60, 30))), ("2", "Spain", Encode(Square(60, 0, 61, 1))));
        if (hasLabel)
        {
            chart.Series[0].Points[1].GetOrCreateLabel().ShowValue = true;
        }

        string[] texts = [.. ChartTestDeck.Texts(deck.Build())];

        Assert.AreEqual(expected, string.Join('|', texts));
    }

    // Nothing in the file is named like the data.
    [TestMethod]
    public void Draw_OtherRegions_IsTheNote()
    {
        using var deck = new ChartTestDeck();
        _ = Add(deck, RegionLabelLayout.None, ("1", "Italy", Encode(Square(0, 0, 60, 30))));

        _ = deck.Build();

        deck.Sink.AssertCodes("PS1706");
    }

    private static RegionMapCache? Read(string markup, int maxPoints = 1000)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(markup));
        return RegionMapCache.Read(stream, maxPoints, default);
    }

    // Adds a map of France and Spain with outlines, as if they had been in a file.
    private static Chart Add(ChartTestDeck deck, RegionLabelLayout names, params (string Id, string Name, string Rings)[] regions)
    {
        Chart chart = ExtendedTestChart.Add(deck, ChartType.RegionMap, [1, 2], ExtendedTestChart.Level("France,Spain"));
        var map = (RegionMapSettings)chart.Series[0].Extended!;
        (map.Projection, map.RegionLabels) = (RegionMapProjection.Mercator, names);
        var geography = new KeptChartContent();
        geography.Preserved.Add(PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.AfterChild(0), Cx, "geoCache", "<cx:geoCache xmlns:cx=\"" + Cx + "\" provider=\"p\">" + Clear(regions) + "</cx:geoCache>", "cx"));
        map.KeepChild("geography", geography);
        return chart;
    }

    private static string Clear(params (string Id, string Name, string Rings)[] regions)
    {
        var text = new StringBuilder("<cx:clear xmlns:cx=\"" + Cx + "\"><cx:geoLocationQueryResults><cx:geoLocationQueryResult><cx:geoLocationQuery countryRegion=\"United States\" adminDistrict1=\"Georgia\" entityType=\"AdminDistrict\"/>"
            + "<cx:geoLocations><cx:geoLocation latitude=\"32.5\" longitude=\"-83.25\" entityName=\"Georgia\" entityType=\"AdminDistrict\"/></cx:geoLocations></cx:geoLocationQueryResult></cx:geoLocationQueryResults><cx:geoDataEntityQueryResults>");
        foreach ((string id, string name, string rings) in regions)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"<cx:geoDataEntityQueryResult><cx:geoDataEntityQuery entityType=\"CountryRegion\" entityId=\"{id}\"/><cx:geoData entityName=\"{name}\" entityId=\"{id}\" east=\"0\" west=\"0\" north=\"0\" south=\"0\"><cx:geoPolygons><cx:geoPolygon polygonId=\"1\" numPoints=\"4\" pcaRings=\"{rings}\"/></cx:geoPolygons></cx:geoData></cx:geoDataEntityQueryResult>");
        }

        return text.Append("</cx:geoDataEntityQueryResults><cx:geoDataPointToEntityQueryResults><cx:geoDataPointToEntityQueryResult><cx:geoDataPointQuery entityType=\"AdminDistrict\" latitude=\"32.5\" longitude=\"-83.25\"/><cx:geoDataPointToEntityQuery entityType=\"AdminDistrict\" entityId=\"1\"/></cx:geoDataPointToEntityQueryResult></cx:geoDataPointToEntityQueryResults></cx:clear>").ToString();
    }

    private static MapPoint[] Square(double west, double south, double east, double north)
    {
        return [new(west, south), new(east, south), new(east, north), new(west, north)];
    }

    // The steps of the public description.
    private static string Encode(MapPoint[] points)
    {
        var text = new StringBuilder();
        (long latitude, long longitude) = (0, 0);
        foreach (MapPoint point in points)
        {
            (long y, long x) = ((long)Math.Round(point.Latitude * 100_000), (long)Math.Round(point.Longitude * 100_000));
            (long down, long across) = (Fold(y - latitude), Fold(x - longitude));
            (latitude, longitude) = (y, x);
            long number = ((down + across) * (down + across + 1) / 2) + down;
            do
            {
                int digit = (int)(number & 31);
                number >>= 5;
                _ = text.Append("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-"[number > 0 ? digit + 32 : digit]);
            }
            while (number > 0);
        }

        return text.ToString();

        static long Fold(long value)
        {
            return value < 0 ? (-2 * value) - 1 : 2 * value;
        }
    }

    private static void AssertNear((double X, double Y) expected, (double X, double Y) actual, double tolerance)
    {
        Assert.AreEqual(expected.X, actual.X, tolerance);
        Assert.AreEqual(expected.Y, actual.Y, tolerance);
    }
}
