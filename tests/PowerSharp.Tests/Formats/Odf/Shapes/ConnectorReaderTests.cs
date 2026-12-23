// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Shapes;

/// <summary>Connectors and glue points (T23.05.04, FR-ODP-120, FR-ODP-130). The routes are the ones LibreOffice 26.8 wrote for these shapes.</summary>
[TestClass]
public sealed class ConnectorReaderTests
{
    private const string Shapes =
        "<draw:rect xml:id=\"a\" draw:id=\"a\" svg:x=\"1cm\" svg:y=\"10cm\" svg:width=\"3cm\" svg:height=\"1.5cm\"/>"
        + "<draw:rect xml:id=\"b\" draw:id=\"b\" svg:x=\"8cm\" svg:y=\"13cm\" svg:width=\"3cm\" svg:height=\"1.5cm\"/>";

    private static Connector Read(OdfReadRun run, string attributes, string shapes = Shapes)
    {
        Slide slide = run.ReadShapes(shapes + "<draw:connector " + attributes + "><text:p/></draw:connector>");
        return slide.Shapes.Shapes.OfType<Connector>().Single();
    }

    private static PresetGeometry Preset(Connector connector)
    {
        return (PresetGeometry)connector.Geometry;
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-120")]
    public void Standard_HasTwoBendsAndConnections()
    {
        using var run = new OdfReadRun();
        Connector connector = Read(
            run,
            "draw:start-shape=\"a\" draw:start-glue-point=\"1\" draw:end-shape=\"b\" draw:end-glue-point=\"3\" svg:x1=\"4cm\" svg:y1=\"10.75cm\" svg:x2=\"8cm\" svg:y2=\"13.75cm\" "
            + "svg:d=\"M4000 10750h2000v3000h2000\" svg:viewBox=\"0 0 4001 3001\"");
        Assert.AreEqual(PresetShape.BentConnector3, Preset(connector).Preset);
        Assert.AreEqual(50_000, Preset(connector).GetAdjustment("adj1"));
        Assert.AreEqual((OdfReadRun.Cm(4), OdfReadRun.Cm(10.75), OdfReadRun.Cm(4), OdfReadRun.Cm(3)), OdfReadRun.Box(connector));

        // The right edge of a rectangle is its site 3 and the left one its site 1 (table 5.3).
        ShapeCollection shapes = run.Presentation.Slides[0].Shapes.Shapes;
        Assert.AreEqual(new ConnectionEnd(shapes[0].Id, 3), connector.Start);
        Assert.AreEqual(new ConnectionEnd(shapes[1].Id, 1), connector.End);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-120")]
    [DataRow("svg:d=\"M4000 10750h3000v3000h1000\"", DisplayName = "from the route")]
    [DataRow("", DisplayName = "from the offset alone")]
    public void Standard_LineSkew_MovesTheMiddleLine(string route)
    {
        using var run = new OdfReadRun();
        Connector connector = Read(run, "draw:line-skew=\"1cm\" svg:x1=\"4cm\" svg:y1=\"10.75cm\" svg:x2=\"8cm\" svg:y2=\"13.75cm\" " + route);
        Assert.AreEqual(75_000, Preset(connector).GetAdjustment("adj1"));
        Assert.IsNull(connector.Start);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-120")]
    public void Standard_OneBend_FollowsTheRoute()
    {
        using var run = new OdfReadRun();
        Connector connector = Read(run, "svg:x1=\"4cm\" svg:y1=\"10.75cm\" svg:x2=\"9.5cm\" svg:y2=\"13cm\" svg:d=\"M4000 10750h5500v2250\"");
        Assert.AreEqual(PresetShape.BentConnector2, Preset(connector).Preset);
        Assert.AreEqual((OdfReadRun.Cm(4), OdfReadRun.Cm(10.75), OdfReadRun.Cm(5.5), OdfReadRun.Cm(2.25)), OdfReadRun.Box(connector));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-120")]
    public void Curve_LeavingDownward_IsAQuarterTurn()
    {
        using var run = new OdfReadRun();
        Connector connector = Read(
            run,
            "draw:type=\"curve\" draw:start-shape=\"a\" draw:start-glue-point=\"2\" draw:end-shape=\"b\" draw:end-glue-point=\"0\" svg:x1=\"2.5cm\" svg:y1=\"11.5cm\" svg:x2=\"9.5cm\" "
            + "svg:y2=\"13cm\" svg:d=\"M2500 11500c0 375 1750 750 3500 750s3500 375 3500 750\"");
        Assert.AreEqual(PresetShape.CurvedConnector3, Preset(connector).Preset);
        Assert.AreEqual(50_000, Preset(connector).GetAdjustment("adj1"));
        Assert.AreEqual(90.0, connector.DeclaredTransform!.Rotation!.Value.Degrees);

        // Turned, the frame is 1.5 cm wide and 7 cm high around (6 cm, 12.25 cm).
        Assert.AreEqual((OdfReadRun.Cm(5.25), OdfReadRun.Cm(8.75), OdfReadRun.Cm(1.5), OdfReadRun.Cm(7)), OdfReadRun.Box(connector));
        (ResolvedEnd start, ResolvedEnd end) = ConnectionResolver.Complete(connector, null, null);
        Assert.AreEqual(OdfReadRun.Cm(2.5), start.X, 2.0);
        Assert.AreEqual(OdfReadRun.Cm(11.5), start.Y, 2.0);
        Assert.AreEqual(OdfReadRun.Cm(9.5), end.X, 2.0);
        Assert.AreEqual(OdfReadRun.Cm(13), end.Y, 2.0);
        Assert.AreEqual(2, connector.Start!.Value.SiteIndex);
        Assert.AreEqual(0, connector.End!.Value.SiteIndex);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-120")]
    public void LineAndLines_AreStraightAndBent()
    {
        const string Ends = " svg:x1=\"4cm\" svg:y1=\"3cm\" svg:x2=\"1cm\" svg:y2=\"1cm\"";
        using var straight = new OdfReadRun();
        Connector line = Read(straight, "draw:type=\"line\"" + Ends);
        Assert.AreEqual(PresetShape.StraightConnector1, Preset(line).Preset);
        Assert.IsTrue(line.DeclaredTransform!.FlipHorizontal);
        Assert.IsTrue(line.DeclaredTransform.FlipVertical);

        using var bent = new OdfReadRun();
        Connector lines = Read(bent, "draw:type=\"lines\"" + Ends);
        Assert.AreEqual(PresetShape.BentConnector3, Preset(lines).Preset);
        Assert.IsTrue(lines.Preserved.Any(static p => p.Text?.Contains("lines", StringComparison.Ordinal) == true), "the type is kept");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-120")]
    // ODF: 0 top, 1 right, 2 bottom, 3 left. A rectangle has the sites top, left, bottom, right; an ellipse has eight, counterclockwise from the top.
    [DataRow("rect", 0, 0)]
    [DataRow("rect", 1, 3)]
    [DataRow("rect", 2, 2)]
    [DataRow("rect", 3, 1)]
    [DataRow("ellipse", 0, 0)]
    [DataRow("ellipse", 1, 6)]
    [DataRow("ellipse", 2, 4)]
    [DataRow("ellipse", 3, 2)]
    public void DefaultGluePoints_AreTheSitesAtTheEdges(string element, int gluePoint, int site)
    {
        using var run = new OdfReadRun();
        string shapes = "<draw:" + element + " draw:id=\"a\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"2cm\"/>";
        Connector connector = Read(run, FormattableString.Invariant($"draw:type=\"line\" draw:start-shape=\"a\" draw:start-glue-point=\"{gluePoint}\" svg:x2=\"20cm\" svg:y2=\"9cm\""), shapes);
        Assert.AreEqual(site, connector.Start!.Value.SiteIndex);

        // Without svg:x1 the line starts at the glue point.
        (double x, double y) = gluePoint switch { 0 => (3.0, 1.0), 1 => (5.0, 2.0), 2 => (3.0, 3.0), _ => (1.0, 2.0) };
        Assert.AreEqual((OdfReadRun.Cm(x), OdfReadRun.Cm(y), OdfReadRun.Cm(20 - x), OdfReadRun.Cm(9 - y)), OdfReadRun.Box(connector));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-120")]
    public void MissingGluePoint_IsTheSiteAtTheEnd()
    {
        using var run = new OdfReadRun();
        Connector connector = Read(run, "draw:type=\"line\" draw:start-shape=\"a\" svg:x1=\"2.5cm\" svg:y1=\"11.5cm\" svg:x2=\"20cm\" svg:y2=\"9cm\"");
        Assert.AreEqual(2, connector.Start!.Value.SiteIndex);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-130")]
    public void CustomGluePoint_OfCustomGeometry_IsASite()
    {
        using var run = new OdfReadRun();
        const string Polygon =
            "<draw:polygon draw:id=\"a\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"2cm\" svg:viewBox=\"0 0 2 2\" draw:points=\"0,0 2,0 1,2\">"
            + "<draw:glue-point draw:id=\"4\" svg:x=\"25%\" svg:y=\"-50%\" draw:escape-direction=\"up\"/>"
            + "<draw:glue-point draw:id=\"9\" svg:x=\"1cm\" svg:y=\"0.5cm\" draw:align=\"top-left\"/></draw:polygon>";
        Connector connector = Read(run, "draw:type=\"line\" draw:start-shape=\"a\" draw:start-glue-point=\"4\" draw:end-shape=\"a\" draw:end-glue-point=\"9\"", Polygon);
        Assert.AreEqual(4, connector.Start!.Value.SiteIndex);
        Assert.AreEqual(5, connector.End!.Value.SiteIndex);

        // 25 % right of the center and on the top edge: (4 cm, 1 cm). 1 cm and 0.5 cm from the corner: (2 cm, 1.5 cm).
        ResolvedEnd[] sites = ConnectionResolver.ResolveAll(run.Presentation.Slides[0].Shapes.Shapes[0]);
        Assert.AreEqual(OdfReadRun.Cm(4), sites[4].X, 1.0);
        Assert.AreEqual(OdfReadRun.Cm(1), sites[4].Y, 1.0);
        Assert.AreEqual(RouteSide.Top, sites[4].Side);
        Assert.AreEqual(OdfReadRun.Cm(2), sites[5].X, 1.0);
        Assert.AreEqual(OdfReadRun.Cm(1.5), sites[5].Y, 1.0);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-130")]
    public void CustomGluePoint_OfAPreset_IsTheNearestSiteAndPreserved()
    {
        using var run = new OdfReadRun();
        const string Rect =
            "<draw:rect draw:id=\"a\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"2cm\"><draw:glue-point draw:id=\"4\" svg:x=\"45%\" svg:y=\"10%\"/></draw:rect>";
        Connector connector = Read(run, "draw:type=\"line\" draw:start-shape=\"a\" draw:start-glue-point=\"4\" svg:x2=\"9cm\" svg:y2=\"9cm\"", Rect);
        Assert.AreEqual(3, connector.Start!.Value.SiteIndex);
        Assert.IsTrue(run.Presentation.Slides[0].Shapes.Shapes[0].Preserved.Any(static p => p.LocalName == "glue-point"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-120")]
    public void UnknownShape_IsReportedAndTheEndIsFree()
    {
        using var run = new OdfReadRun();
        Connector connector = Read(run, "draw:start-shape=\"nowhere\" svg:x1=\"4cm\" svg:y1=\"1cm\" svg:x2=\"8cm\" svg:y2=\"2cm\"");
        Assert.IsNull(connector.Start);
        Assert.AreEqual(1, run.Count("PS2306"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-120")]
    public void ConnectorBeforeItsShapes_AndInsideAGroup_IsAttached()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes(
            "<draw:g><draw:connector draw:start-shape=\"a\" draw:start-glue-point=\"1\" draw:end-shape=\"b\" draw:end-glue-point=\"3\" svg:x1=\"4cm\" svg:y1=\"10.75cm\" svg:x2=\"8cm\" "
            + "svg:y2=\"13.75cm\"/></draw:g>" + Shapes);
        var connector = (Connector)((GroupShape)slide.Shapes.Shapes[0]).Shapes[0];
        Assert.AreEqual(slide.Shapes.Shapes[1].Id, connector.Start!.Value.ShapeId);
        Assert.AreEqual(slide.Shapes.Shapes[2].Id, connector.End!.Value.ShapeId);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-120")]
    [DataRow("svg:x1=\"0cm\" svg:y1=\"0cm\" svg:x2=\"0cm\" svg:y2=\"0cm\" svg:d=\"M0 0z\"", DisplayName = "no length")]
    [DataRow("svg:x1=\"0cm\" svg:y1=\"0cm\" svg:x2=\"5cm\" svg:y2=\"0cm\" svg:d=\"M0 0h99999999999999v5h-1\"", DisplayName = "route out of reach")]
    [DataRow("svg:x1=\"70000000cm\" svg:y1=\"0cm\" svg:x2=\"-70000000cm\" svg:y2=\"70000000cm\"", DisplayName = "ends at the limits")]
    public void DamagedConnectors_StillRead(string attributes)
    {
        using var run = new OdfReadRun();
        Assert.IsNotNull(Read(run, attributes).DeclaredTransform);
    }
}
