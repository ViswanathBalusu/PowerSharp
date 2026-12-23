// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Shapes;

/// <summary>Rectangles, ellipses, lines, polygons and paths (T23.05.02, FR-ODP-114 to FR-ODP-118), one fixture for each element and kind.</summary>
[TestClass]
public sealed class BasicShapeReaderTests
{
    private const string Box = " svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"4cm\" svg:height=\"2cm\" ";

    private static Shape Read(OdfReadRun run, string xml)
    {
        return run.ReadShapes(xml).Shapes.Shapes[0];
    }

    private static PresetGeometry Preset(string xml)
    {
        using var run = new OdfReadRun();
        Shape shape = Read(run, xml);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
        return (PresetGeometry)((AutoShape)shape).Geometry!;
    }

    private static string Commands(ShapeGeometry geometry)
    {
        return string.Join(' ', ((CustomGeometry)geometry).Paths[0].Commands.Select(static c => c switch
        {
            MoveToCommand move => "M" + move.Point.X + "," + move.Point.Y,
            LineToCommand line => "L" + line.Point.X + "," + line.Point.Y,
            CloseCommand => "Z",
            _ => c.GetType().Name,
        }));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-114")]
    public void Rect_IsARectangle()
    {
        using var run = new OdfReadRun();
        var shape = (AutoShape)Read(run, "<draw:rect" + Box + "><text:p>Hello</text:p></draw:rect>");
        Assert.AreEqual(PresetShape.Rectangle, ((PresetGeometry)shape.Geometry!).Preset);
        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(2), OdfReadRun.Cm(4), OdfReadRun.Cm(2)), OdfReadRun.Box(shape));
        Assert.AreEqual("Hello", OdfReadRun.Text(shape));
        Assert.IsFalse(shape.IsTextBox);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-114")]
    [DataRow("0.5cm", 25_000L, DisplayName = "a quarter of the shorter side")]
    [DataRow("5cm", 50_000L, DisplayName = "more than half is half")]
    public void Rect_CornerRadius_IsRelativeToTheShorterSide(string radius, long adjustment)
    {
        PresetGeometry geometry = Preset("<draw:rect" + Box + "draw:corner-radius=\"" + radius + "\"/>");
        Assert.AreEqual(PresetShape.RoundRectangle, geometry.Preset);
        Assert.AreEqual(adjustment, geometry.GetAdjustment("adj"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-114")]
    public void Rect_ZeroCornerRadius_IsARectangle()
    {
        Assert.AreEqual(PresetShape.Rectangle, Preset("<draw:rect" + Box + "draw:corner-radius=\"0cm\"/>").Preset);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-115")]
    [DataRow("ellipse", "", DisplayName = "ellipse")]
    [DataRow("circle", "draw:kind=\"full\"", DisplayName = "full circle")]
    [DataRow("ellipse", "draw:kind=\"section\" draw:start-angle=\"0\" draw:end-angle=\"360\"", DisplayName = "section of the whole turn")]
    public void Ellipse_Full_IsAnEllipse(string element, string attributes)
    {
        Assert.AreEqual(PresetShape.Ellipse, Preset("<draw:" + element + Box + attributes + "/>").Preset);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-115")]
    // On a circle the angles only change their sense: from 0 to 90 counterclockwise is from 270 to 0 clockwise.
    [DataRow("section", PresetShape.Pie, 2.0, "0", "90", 270.0, 0.0)]
    [DataRow("cut", PresetShape.Chord, 2.0, "30", "200", 160.0, 330.0)]
    [DataRow("arc", PresetShape.Arc, 2.0, "45", "135", 225.0, 315.0)]
    // On an ellipse twice as wide as high, 45 degrees of the circle are atan(1/2) = 26.565 degrees of direction, as LibreOffice draws them.
    [DataRow("section", PresetShape.Pie, 4.0, "0", "45", 333.434949, 0.0)]
    public void Ellipse_Kinds_ConvertTheAngles(string kind, PresetShape preset, double width, string start, string end, double first, double second)
    {
        PresetGeometry geometry = Preset(FormattableString.Invariant(
            $"<draw:ellipse svg:width=\"{width}cm\" svg:height=\"2cm\" draw:kind=\"{kind}\" draw:start-angle=\"{start}\" draw:end-angle=\"{end}\"/>"));
        Assert.AreEqual(preset, geometry.Preset);
        Assert.AreEqual(first, geometry.GetAdjustment("adj1") / 60_000.0, 0.0001);
        Assert.AreEqual(second, geometry.GetAdjustment("adj2") / 60_000.0, 0.0001);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-115")]
    public void Ellipse_ArcHasNoFill_AndEqualAnglesAreNotAWholeTurn()
    {
        using var run = new OdfReadRun();
        var arc = (AutoShape)Read(run, "<draw:ellipse" + Box + "draw:kind=\"arc\" draw:start-angle=\"0\" draw:end-angle=\"90\"/>");
        Assert.AreEqual(Fill.None, arc.Format.Fill);
        PresetGeometry thin = Preset("<draw:circle svg:width=\"2cm\" svg:height=\"2cm\" draw:kind=\"section\" draw:start-angle=\"45\" draw:end-angle=\"45\"/>");
        Assert.AreEqual(1, thin.GetAdjustment("adj2") - thin.GetAdjustment("adj1"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-115")]
    public void Circle_ByCenterAndRadius_HasItsBox()
    {
        using var run = new OdfReadRun();
        Shape shape = Read(run, "<draw:circle svg:cx=\"5cm\" svg:cy=\"4cm\" svg:r=\"1cm\"/>");
        Assert.AreEqual((OdfReadRun.Cm(4), OdfReadRun.Cm(3), OdfReadRun.Cm(2), OdfReadRun.Cm(2)), OdfReadRun.Box(shape));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-116")]
    [DataRow("1cm", "1cm", "4cm", "3cm", false, false)]
    [DataRow("4cm", "1cm", "1cm", "3cm", true, false)]
    [DataRow("1cm", "3cm", "4cm", "1cm", false, true)]
    [DataRow("4cm", "3cm", "1cm", "1cm", true, true)]
    public void Line_EndpointOrder_GivesTheFlips(string x1, string y1, string x2, string y2, bool flipHorizontal, bool flipVertical)
    {
        using var run = new OdfReadRun();
        var line = (Connector)Read(run, $"<draw:line svg:x1=\"{x1}\" svg:y1=\"{y1}\" svg:x2=\"{x2}\" svg:y2=\"{y2}\"><text:p/></draw:line>");
        Assert.AreEqual(PresetShape.StraightConnector1, ((PresetGeometry)line.Geometry).Preset);
        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(1), OdfReadRun.Cm(3), OdfReadRun.Cm(2)), OdfReadRun.Box(line));
        Assert.AreEqual(flipHorizontal, line.DeclaredTransform!.FlipHorizontal ?? false);
        Assert.AreEqual(flipVertical, line.DeclaredTransform.FlipVertical ?? false);
        Assert.IsNull(line.Start);
        Assert.IsNull(line.End);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-117")]
    public void PolylineAndPolygon_ScaleTheViewBox()
    {
        // 4 cm by 2 cm for 400 by 100 units: 3,600 and 7,200 EMU to the unit.
        const string Points = " svg:viewBox=\"0 0 400 100\" draw:points=\"0,100 200,0 400,100\"/>";
        using var open = new OdfReadRun();
        var line = (AutoShape)Read(open, "<draw:polyline" + Box + Points);
        Assert.AreEqual("M0,720000 L720000,0 L1440000,720000", Commands(line.Geometry!));
        Assert.AreEqual(PathFillMode.None, ((CustomGeometry)line.Geometry!).Paths[0].Fill);

        using var closed = new OdfReadRun();
        var polygon = (AutoShape)Read(closed, "<draw:polygon" + Box + Points);
        Assert.AreEqual("M0,720000 L720000,0 L1440000,720000 Z", Commands(polygon.Geometry!));
        Assert.AreEqual(PathFillMode.Normal, ((CustomGeometry)polygon.Geometry!).Paths[0].Fill);
        Assert.HasCount(4, ((CustomGeometry)polygon.Geometry).ConnectionSites);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-117")]
    [DataRow("")]
    [DataRow("1,2")]
    [DataRow("1,2 3")]
    [DataRow("1,2 a,b")]
    public void Polygon_InvalidPoints_IsReportedAndPreserved(string points)
    {
        using var run = new OdfReadRun();
        var shape = (AutoShape)Read(run, "<draw:polygon" + Box + "draw:points=\"" + points + "\"/>");
        Assert.AreEqual(1, run.Count("PS2308"));
        Assert.AreEqual(PresetShape.Rectangle, ((PresetGeometry)shape.Geometry!).Preset);
        Assert.IsTrue(shape.Preserved.Any(static p => p.LocalName == "points"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-118")]
    [DataRow(3, PresetShape.Triangle)]
    [DataRow(4, PresetShape.Diamond)]
    [DataRow(5, PresetShape.Pentagon)]
    [DataRow(6, PresetShape.Hexagon)]
    [DataRow(8, PresetShape.Octagon)]
    public void RegularPolygon_Convex_IsAPreset(int corners, PresetShape preset)
    {
        Assert.AreEqual(preset, Preset(FormattableString.Invariant($"<draw:regular-polygon svg:width=\"3cm\" svg:height=\"3cm\" draw:corners=\"{corners}\" draw:concave=\"false\"/>")).Preset);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-118")]
    // The inner radius is cos(180 degrees / n) times (1 - sharpness), and the adjust value half of it in 100,000ths.
    [DataRow(4, "50%", PresetShape.Star4, 17_678L)]
    [DataRow(5, "50%", PresetShape.Star5, 20_225L)]
    [DataRow(6, "0%", PresetShape.Star6, 43_301L)]
    [DataRow(8, "100%", PresetShape.Star8, 0L)]
    [DataRow(12, "20%", PresetShape.Star12, 38_637L)]
    public void RegularPolygon_Concave_IsAStar(int corners, string sharpness, PresetShape preset, long adjustment)
    {
        PresetGeometry star = Preset(FormattableString.Invariant(
            $"<draw:regular-polygon svg:width=\"3cm\" svg:height=\"3cm\" draw:corners=\"{corners}\" draw:concave=\"true\" draw:sharpness=\"{sharpness}\"/>"));
        Assert.AreEqual(preset, star.Preset);
        Assert.AreEqual(adjustment, star.GetAdjustment("adj"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-118")]
    public void RegularPolygon_OtherCorners_IsCustomGeometryThatFillsTheBox()
    {
        using var run = new OdfReadRun();
        var shape = (AutoShape)Read(run, "<draw:regular-polygon svg:width=\"4cm\" svg:height=\"2cm\" draw:corners=\"9\" draw:concave=\"false\"/>");
        PathCommand[] commands = [.. ((CustomGeometry)shape.Geometry!).Paths[0].Commands];
        Assert.HasCount(10, commands);
        GeometryPoint[] points = [.. commands.Take(9).Select(static c => c is MoveToCommand move ? move.Point : ((LineToCommand)c).Point)];
        Assert.AreEqual(0, points.Min(static p => p.X.Literal));
        Assert.AreEqual(1_440_000, points.Max(static p => p.X.Literal));
        Assert.AreEqual(0, points.Min(static p => p.Y.Literal));
        Assert.AreEqual(720_000, points.Max(static p => p.Y.Literal));

        // The first corner is at the top in the middle.
        Assert.AreEqual(720_000, points[0].X.Literal);
        Assert.AreEqual(0, points[0].Y.Literal);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-118")]
    public void RegularPolygon_MoreCornersThanTheLimit_FailsBeforeAllocating()
    {
        using var run = new OdfReadRun();
        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Read(run, "<draw:regular-polygon svg:width=\"4cm\" svg:height=\"2cm\" draw:corners=\"9223372036854775807\" draw:concave=\"true\" draw:sharpness=\"5%\"/>"));
        Assert.AreEqual("MaxSvgPathCommandsPerShape", error.LimitId.ToString());
    }
}
