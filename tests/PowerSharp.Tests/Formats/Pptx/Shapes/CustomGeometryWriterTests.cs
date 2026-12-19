// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the writer of <c>a:custGeom</c> (T09.04.03, SR-SHP-052, SR-SHP-053, SR-SHP-058, SR-SHP-059, SR-SHP-060): the markup written for geometry made through the API and for geometry that was read, hand-written from
/// ECMA-376 Part 1 section 20.1.9 (<c>CT_CustomGeometry2D</c>: <c>a:avLst</c>, <c>a:gdLst</c>, <c>a:ahLst</c>, <c>a:cxnLst</c>, <c>a:rect</c>, <c>a:pathLst</c>; the attributes of each element in the order of the schema)
/// and spec 09 section 3.5, and read-write-read identity on the fixtures of the reader tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-052")]
[Requirement("SR-SHP-053")]
[Requirement("SR-SHP-058")]
[Requirement("SR-SHP-059")]
[Requirement("SR-SHP-060")]
public sealed class CustomGeometryWriterTests
{
    private static GeometryValue V(long literal)
    {
        return GeometryValue.Of(literal);
    }

    private static GeometryValue G(string name)
    {
        return GeometryValue.Guide(name);
    }

    private static GeometryPoint Pt(GeometryValue x, GeometryValue y)
    {
        return new GeometryPoint(x, y);
    }

    private static GeometryGuide Gd(string name, string formula)
    {
        return new GeometryGuide(name, GuideFormula.Parse(formula, name));
    }

    private static CustomGeometry Geometry(params GeometryPath[] paths)
    {
        return new CustomGeometry([], [], [], [], null, paths);
    }

    private static GeometryPath Path(params PathCommand[] commands)
    {
        return new GeometryPath(0, 0, PathFillMode.Normal, true, true, commands);
    }

    // The p:spPr of one shape that holds the geometry, written from the model.
    private static (XElement SpPr, XElement Tree, string[] Codes) WriteGeometry(ShapeGeometry? geometry)
    {
        var tree = new ShapeTree();
        var shape = new AutoShape { Name = "Box" };
        tree.Shapes.Add(shape);
        var geometries = new ShapeGeometryTable();
        geometries.Set(shape, geometry);
        XElement written = GeometryTreeHarness.Write(tree, geometries, out string[] codes);
        return (GeometryTreeHarness.ShapeProperties(written).Single(), written, codes);
    }

    private static string Content(ShapeGeometry? geometry)
    {
        (XElement spPr, _, string[] codes) = WriteGeometry(geometry);
        Assert.AreEqual(string.Empty, string.Join(", ", codes), "Nothing is reported on a write.");
        return GeometryTreeHarness.Content(spPr);
    }

    // The same markup in the order of the schema and of the writer, for attributes too.
    private static void AssertMarkup(string expected, ShapeGeometry? geometry)
    {
        Assert.AreEqual(expected, Content(geometry));
    }

    private static CustomGeometryRead ReadOf(GeometryTreeHarness.Reading reading)
    {
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        Assert.IsTrue(reading.Geometries.TryGetCustomRead(shape, out CustomGeometryRead read));
        return read;
    }

    private static string WriteRead(string custGeom, out GeometryTreeHarness.Reading reading)
    {
        reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, custGeom));
        XElement written = GeometryTreeHarness.Write(reading, out string[] codes);
        Assert.AreEqual(string.Empty, string.Join(", ", codes), "Nothing is reported on a write.");
        return GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single());
    }

    // ---- geometry made through the API (SR-SHP-060) ----

    [TestMethod]
    public void Write_ApiGeometry_UsesThePowerPointForm()
    {
        CustomGeometry geometry = Geometry(
            new GeometryPath(
                100,
                100,
                PathFillMode.Normal,
                true,
                true,
                [new MoveToCommand(Pt(V(0), V(100))), new LineToCommand(Pt(V(50), V(0))), new LineToCommand(Pt(V(100), V(100))), new CloseCommand()]));

        AssertMarkup(
            "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst>"
            + "<a:path w=\"100\" h=\"100\"><a:moveTo><a:pt x=\"0\" y=\"100\"/></a:moveTo><a:lnTo><a:pt x=\"50\" y=\"0\"/></a:lnTo><a:lnTo><a:pt x=\"100\" y=\"100\"/></a:lnTo><a:close/></a:path>"
            + "</a:pathLst></a:custGeom>",
            geometry);
    }

    [TestMethod]
    public void Write_ApiGeometryWithoutPaths_StillHasTheRequiredPathList()
    {
        AssertMarkup(
            "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst/></a:custGeom>",
            Geometry());
    }

    [TestMethod]
    public void Write_ApiGeometryWithATextRectangle_WritesItInsteadOfTheDefault()
    {
        CustomGeometry geometry = Geometry(Path()) with { TextRect = new GeometryTextRect(V(10), G("t"), G("x1"), V(-20)) };

        AssertMarkup(
            "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"10\" t=\"t\" r=\"x1\" b=\"-20\"/><a:pathLst><a:path/></a:pathLst></a:custGeom>",
            geometry);
    }

    [TestMethod]
    public void Write_PathAttributesAtTheirDefault_AreLeftOutAndTheOthersAreWrittenInSchemaOrder()
    {
        CustomGeometry geometry = Geometry(
            Path(),
            new GeometryPath(7, 0, PathFillMode.Normal, true, true, []),
            new GeometryPath(0, 9, PathFillMode.Normal, true, true, []),
            new GeometryPath(0, 0, PathFillMode.None, true, true, []),
            new GeometryPath(0, 0, PathFillMode.Normal, false, true, []),
            new GeometryPath(0, 0, PathFillMode.Normal, true, false, []),
            new GeometryPath(11, 12, PathFillMode.Lighten, false, false, []));

        AssertMarkup(
            "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst>"
            + "<a:path/><a:path w=\"7\"/><a:path h=\"9\"/><a:path fill=\"none\"/><a:path stroke=\"0\"/><a:path extrusionOk=\"0\"/>"
            + "<a:path w=\"11\" h=\"12\" fill=\"lighten\" stroke=\"0\" extrusionOk=\"0\"/>"
            + "</a:pathLst></a:custGeom>",
            geometry);
    }

    [TestMethod]
    [DataRow(PathFillMode.None, "none")]
    [DataRow(PathFillMode.Lighten, "lighten")]
    [DataRow(PathFillMode.LightenLess, "lightenLess")]
    [DataRow(PathFillMode.Darken, "darken")]
    [DataRow(PathFillMode.DarkenLess, "darkenLess")]
    public void Write_EveryFillMode_IsWrittenAsItsToken(PathFillMode mode, string token)
    {
        CustomGeometry geometry = Geometry(new GeometryPath(0, 0, mode, true, true, []));

        StringAssert.Contains(Content(geometry), "<a:path fill=\"" + token + "\"/>");
    }

    [TestMethod]
    public void Write_AFillModeOutsideTheEnumeration_IsWrittenAsNorm()
    {
        CustomGeometry geometry = Geometry(new GeometryPath(0, 0, (PathFillMode)99, true, true, []));

        Assert.IsFalse(Content(geometry).Contains("fill=", StringComparison.Ordinal), "norm is the default and is left out of geometry that was not read.");
    }

    [TestMethod]
    public void Write_APathSizeOutsideTheType_IsClampedAndReported()
    {
        CustomGeometry geometry = Geometry(new GeometryPath(27_273_042_316_901, -5, PathFillMode.Normal, true, true, []));

        (XElement spPr, _, string[] codes) = WriteGeometry(geometry);

        StringAssert.Contains(GeometryTreeHarness.Content(spPr), "<a:path w=\"27273042316900\" h=\"0\"/>");
        Assert.AreEqual("PS0420", string.Join(", ", codes.Distinct()), "A clamped coordinate is reported once for each part and element.");
    }

    // ---- guides (SR-SHP-053) ----

    [TestMethod]
    public void Write_Guides_AreWrittenInTheirListsWithTheTextOfTheirFormulas()
    {
        var constructed = new GeometryGuide("g3", new GuideFormula(GuideOperator.MultiplyDivide, G("w"), V(3), V(4)));
        var geometry = new CustomGeometry([Gd("adj1", "val 25000"), Gd("adj2", "val   -5")], [Gd("x1", "*/ w  adj1 100000"), constructed], [], [], null, []);

        AssertMarkup(
            "<a:custGeom><a:avLst><a:gd name=\"adj1\" fmla=\"val 25000\"/><a:gd name=\"adj2\" fmla=\"val   -5\"/></a:avLst>"
            + "<a:gdLst><a:gd name=\"x1\" fmla=\"*/ w  adj1 100000\"/><a:gd name=\"g3\" fmla=\"*/ w 3 4\"/></a:gdLst>"
            + "<a:ahLst/><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst/></a:custGeom>",
            geometry);
    }

    [TestMethod]
    public void Write_AFormulaThatWasChanged_IsWrittenInItsCanonicalForm()
    {
        GeometryGuide original = Gd("x1", "+-   w   0  h");
        var geometry = new CustomGeometry([], [original with { Formula = original.Formula with { A = G("l") } }], [], [], null, []);

        StringAssert.Contains(Content(geometry), "<a:gd name=\"x1\" fmla=\"+- l 0 h\"/>");
    }

    [TestMethod]
    public void Write_ANameWithACharacterThatXmlForbids_IsEscapedAsAnXstring()
    {
        var geometry = new CustomGeometry([], [new GeometryGuide("a\u0001b", GuideFormula.Parse("val 1"))], [], [], null, []);

        StringAssert.Contains(Content(geometry), "<a:gd name=\"a_x0001_b\" fmla=\"val 1\"/>");
    }

    // ---- handles, sites ----

    [TestMethod]
    public void Write_Handles_HaveTheirAttributesInSchemaOrderAndTheirPosition()
    {
        var geometry = new CustomGeometry(
            [],
            [],
            [
                new XYHandle(Pt(G("x1"), G("t")), "adj1", V(0), V(100_000), "adj2", V(-10), G("x1")),
                new PolarHandle(Pt(G("r"), G("vc")), "adj1", V(0), V(100_000), "adj2", V(0), G("ang")),
                new XYHandle(Pt(V(1), V(2)), null, null, null, null, null, null),
                new PolarHandle(Pt(V(3), V(4)), null, null, V(5), "adj", null, null),
            ],
            [],
            null,
            []);

        AssertMarkup(
            "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst>"
            + "<a:ahXY gdRefX=\"adj1\" minX=\"0\" maxX=\"100000\" gdRefY=\"adj2\" minY=\"-10\" maxY=\"x1\"><a:pos x=\"x1\" y=\"t\"/></a:ahXY>"
            + "<a:ahPolar gdRefR=\"adj1\" minR=\"0\" maxR=\"100000\" gdRefAng=\"adj2\" minAng=\"0\" maxAng=\"ang\"><a:pos x=\"r\" y=\"vc\"/></a:ahPolar>"
            + "<a:ahXY><a:pos x=\"1\" y=\"2\"/></a:ahXY>"
            + "<a:ahPolar maxR=\"5\" gdRefAng=\"adj\"><a:pos x=\"3\" y=\"4\"/></a:ahPolar>"
            + "</a:ahLst><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst/></a:custGeom>",
            geometry);
    }

    [TestMethod]
    public void Write_ConnectionSites_AreWrittenInOrder()
    {
        var geometry = new CustomGeometry([], [], [], [new ConnectionSite(V(0), Pt(G("l"), G("t"))), new ConnectionSite(G("ang"), Pt(G("x1"), V(100)))], null, []);

        AssertMarkup(
            "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst><a:cxn ang=\"0\"><a:pos x=\"l\" y=\"t\"/></a:cxn><a:cxn ang=\"ang\"><a:pos x=\"x1\" y=\"100\"/></a:cxn></a:cxnLst>"
            + "<a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst/></a:custGeom>",
            geometry);
    }

    // ---- commands (SR-SHP-059) ----

    [TestMethod]
    public void Write_EveryCommand_IsWrittenInOrderWithItsPoints()
    {
        CustomGeometry geometry = Geometry(
            Path(
                new MoveToCommand(Pt(V(0), V(0))),
                new LineToCommand(Pt(G("x1"), V(-50))),
                new ArcToCommand(G("wd2"), G("hd2"), G("cd4"), V(5_400_000)),
                new QuadraticBezierToCommand(Pt(V(1), V(2)), Pt(V(3), G("y1"))),
                new CubicBezierToCommand(Pt(V(4), V(5)), Pt(V(6), V(7)), Pt(V(8), V(9))),
                new CloseCommand()));

        AssertMarkup(
            "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst><a:path>"
            + "<a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo>"
            + "<a:lnTo><a:pt x=\"x1\" y=\"-50\"/></a:lnTo>"
            + "<a:arcTo wR=\"wd2\" hR=\"hd2\" stAng=\"cd4\" swAng=\"5400000\"/>"
            + "<a:quadBezTo><a:pt x=\"1\" y=\"2\"/><a:pt x=\"3\" y=\"y1\"/></a:quadBezTo>"
            + "<a:cubicBezTo><a:pt x=\"4\" y=\"5\"/><a:pt x=\"6\" y=\"7\"/><a:pt x=\"8\" y=\"9\"/></a:cubicBezTo>"
            + "<a:close/>"
            + "</a:path></a:pathLst></a:custGeom>",
            geometry);
    }

    [TestMethod]
    public void Write_SeveralPaths_AreWrittenInPaintOrder()
    {
        CustomGeometry geometry = Geometry(
            new GeometryPath(
                1000,
                1000,
                PathFillMode.Normal,
                true,
                true,
                [new MoveToCommand(Pt(V(0), V(0))), new LineToCommand(Pt(V(1000), V(0))), new LineToCommand(Pt(V(1000), V(1000))), new CloseCommand()]),
            new GeometryPath(0, 0, PathFillMode.None, true, true, [new MoveToCommand(Pt(V(5), V(5))), new LineToCommand(Pt(V(6), V(6)))]));

        XElement[] paths = [.. WriteGeometry(geometry).SpPr.Descendants(XName.Get("path", GeometryTreeHarness.A))];

        Assert.HasCount(2, paths, "The file order is the paint order.");
        Assert.AreEqual("1000", (string?)paths[0].Attribute("w"));
        Assert.AreEqual("none", (string?)paths[1].Attribute("fill"));
    }
    // ---- other geometry, arguments, culture ----

    [TestMethod]
    public void Write_ANewShapeWithoutGeometry_WritesNoCustomGeometry()
    {
        // It is a rectangle in the model and gets that preset (FR-SHP-061).
        Assert.AreEqual("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", Content(null));
    }

    [TestMethod]
    public void Write_ChecksItsArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomGeometryWriter.Write(null!, new AutoShape()));
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomGeometryWriter.Write(null!, new AutoShape(), Geometry()));
    }

    [TestMethod]
    public void Write_DoesNotDependOnTheCulture()
    {
        CustomGeometry geometry = Geometry(
            new GeometryPath(1_234_567, 7_654_321, PathFillMode.Normal, true, true, [new MoveToCommand(Pt(V(-1_234_567), V(9_876_543_210))), new ArcToCommand(V(1), V(2), V(-3), V(5_400_000))]));
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string invariant = Content(geometry);
            foreach (string name in new[] { "tr-TR", "ar-SA", "fa-IR", "de-DE", "hi-IN" })
            {
                CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo(name);
                Assert.AreEqual(invariant, Content(geometry), name);
            }

            StringAssert.Contains(invariant, "<a:pt x=\"-1234567\" y=\"9876543210\"/>");
            StringAssert.Contains(invariant, "w=\"1234567\" h=\"7654321\"");
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // ---- geometry that was read ----

    private const string ReadAndWritten =
        "<a:custGeom>"
        + "<a:avLst><a:gd name=\"adj1\" fmla=\"val 25000\"/><a:gd name=\"adj2\" fmla=\"  val   -5 \"/></a:avLst>"
        + "<a:gdLst><a:gd name=\"x1\" fmla=\"*/ w adj1 100000\"/><a:gd name=\"y1\" fmla=\"+- h 0 adj2\"/><a:gd name=\"ang\" fmla=\"val 5400000\"/></a:gdLst>"
        + "<a:ahLst>"
        + "<a:ahXY gdRefX=\"adj1\" minX=\"0\" maxX=\"100000\" gdRefY=\"adj2\" minY=\"-10\" maxY=\"x1\"><a:pos x=\"x1\" y=\"t\"/></a:ahXY>"
        + "<a:ahPolar gdRefR=\"adj1\" minR=\"0\" maxR=\"100000\" gdRefAng=\"adj2\" minAng=\"0\" maxAng=\"ang\"><a:pos x=\"r\" y=\"vc\"/></a:ahPolar>"
        + "</a:ahLst>"
        + "<a:cxnLst><a:cxn ang=\"0\"><a:pos x=\"l\" y=\"t\"/></a:cxn><a:cxn ang=\"ang\"><a:pos x=\"x1\" y=\"100\"/></a:cxn></a:cxnLst>"
        + "<a:rect l=\"l\" t=\"t\" r=\"x1\" b=\"b\"/>"
        + "<a:pathLst>"
        + "<a:path w=\"100\" h=\"200\" fill=\"lighten\" stroke=\"0\" extrusionOk=\"0\">"
        + "<a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo>"
        + "<a:lnTo><a:pt x=\"x1\" y=\"-50\"/></a:lnTo>"
        + "<a:arcTo wR=\"wd2\" hR=\"hd2\" stAng=\"cd4\" swAng=\"5400000\"/>"
        + "<a:quadBezTo><a:pt x=\"1\" y=\"2\"/><a:pt x=\"3\" y=\"y1\"/></a:quadBezTo>"
        + "<a:cubicBezTo><a:pt x=\"4\" y=\"5\"/><a:pt x=\"6\" y=\"7\"/><a:pt x=\"8\" y=\"9\"/></a:cubicBezTo>"
        + "<a:close/>"
        + "</a:path>"
        + "<a:path/>"
        + "</a:pathLst>"
        + "</a:custGeom>";

    [TestMethod]
    public void Write_EveryElementAndAttributeThatWasRead_IsWrittenBackWithTheTextOfTheFile()
    {
        // The fixture of the reader tests, with its booleans as 0 and 1: the formulas keep their spaces, everything else is in the form of the writer.
        string written = WriteRead(CustomGeometryReaderTests.FullGeometry, out _);

        Assert.AreEqual(ReadAndWritten, written);
    }

    [TestMethod]
    public void Write_ChildrenInAnyOrder_AreWrittenInTheOrderOfTheSchemaWithTheEmptyListsOfTheFile()
    {
        string written = WriteRead("<a:custGeom><a:pathLst/><a:rect l=\"1\" t=\"2\" r=\"3\" b=\"4\"/><a:cxnLst/><a:ahLst/><a:gdLst/><a:avLst/></a:custGeom>", out _);

        Assert.AreEqual("<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"1\" t=\"2\" r=\"3\" b=\"4\"/><a:pathLst/></a:custGeom>", written);
    }

    [TestMethod]
    public void Write_OnlyAPathList_HasNoListsAndNoTextRectangle()
    {
        string written = WriteRead("<a:custGeom><a:pathLst><a:path><a:close/></a:path></a:pathLst></a:custGeom>", out _);

        Assert.AreEqual("<a:custGeom><a:pathLst><a:path><a:close/></a:path></a:pathLst></a:custGeom>", written);
    }

    [TestMethod]
    public void Write_AFileWithoutAPathList_GainsTheRequiredEmptyOne()
    {
        string written = WriteRead("<a:custGeom><a:avLst/></a:custGeom>", out GeometryTreeHarness.Reading reading);

        Assert.Contains("PS0907", reading.Codes, "The missing list is reported at the read.");
        Assert.AreEqual("<a:custGeom><a:avLst/><a:pathLst/></a:custGeom>", written);
    }

    [TestMethod]
    public void Write_PathAttributesThatTheFileWroteAtTheirDefault_AreWrittenAndTheOthersAreNot()
    {
        string written = WriteRead(
            "<a:custGeom><a:pathLst><a:path w=\"0\" h=\"5\" fill=\"norm\" stroke=\"true\"/><a:path extrusionOk=\"1\"/><a:path/><a:path stroke=\"0\" w=\"3\"/></a:pathLst></a:custGeom>",
            out _);

        Assert.AreEqual(
            "<a:custGeom><a:pathLst><a:path w=\"0\" h=\"5\" fill=\"norm\" stroke=\"1\"/><a:path extrusionOk=\"1\"/><a:path/><a:path w=\"3\" stroke=\"0\"/></a:pathLst></a:custGeom>",
            written);
    }

    [TestMethod]
    public void Write_AnEditedPath_KeepsTheAttributesTheFileDeclaredAndAddsNonDefaultOnes()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, "<a:custGeom><a:pathLst><a:path w=\"4\" h=\"4\"/><a:path/></a:pathLst></a:custGeom>"));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        var geometry = (CustomGeometry)reading.Geometries.Get(shape)!;
        reading.Geometries.Set(shape, geometry with { Paths = [geometry.Paths[0] with { Width = 0 }, geometry.Paths[1] with { Fill = PathFillMode.Darken }] });

        XElement written = GeometryTreeHarness.Write(reading, out _);

        Assert.AreEqual(
            "<a:custGeom><a:pathLst><a:path w=\"0\" h=\"4\"/><a:path fill=\"darken\"/></a:pathLst></a:custGeom>",
            GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
    }

    [TestMethod]
    public void Write_AListThatTheFileLackedAndTheModelNowHolds_IsWritten()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, "<a:custGeom><a:pathLst/></a:custGeom>"));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        var geometry = (CustomGeometry)reading.Geometries.Get(shape)!;
        reading.Geometries.Set(
            shape,
            geometry with { Guides = [Gd("g", "val 1")], ConnectionSites = [new ConnectionSite(V(0), Pt(V(1), V(2)))], TextRect = new GeometryTextRect(V(1), V(2), V(3), V(4)) });

        XElement written = GeometryTreeHarness.Write(reading, out _);

        Assert.AreEqual(
            "<a:custGeom><a:gdLst><a:gd name=\"g\" fmla=\"val 1\"/></a:gdLst><a:cxnLst><a:cxn ang=\"0\"><a:pos x=\"1\" y=\"2\"/></a:cxn></a:cxnLst><a:rect l=\"1\" t=\"2\" r=\"3\" b=\"4\"/><a:pathLst/></a:custGeom>",
            GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
    }

    [TestMethod]
    public void Write_ATextRectangleThatWasRemoved_IsNotReplacedByTheDefaultOne()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, "<a:custGeom><a:rect l=\"1\" t=\"2\" r=\"3\" b=\"4\"/><a:pathLst/></a:custGeom>"));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        var geometry = (CustomGeometry)reading.Geometries.Get(shape)!;
        reading.Geometries.Set(shape, geometry with { TextRect = null });

        XElement written = GeometryTreeHarness.Write(reading, out _);

        Assert.AreEqual("<a:custGeom><a:pathLst/></a:custGeom>", GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
    }

    [TestMethod]
    public void Write_AFormulaThatIsUnchanged_IsWrittenVerbatimAndAnEditedOneIsNot()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(
            GeometryTreeHarness.Sp(2, "<a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"val  7\"/></a:avLst><a:gdLst><a:gd name=\"g\" fmla=\"*/   w  1   2\"/><a:gd name=\"h2\" fmla=\"+-  h 0  1\"/></a:gdLst><a:pathLst/></a:custGeom>"));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        var geometry = (CustomGeometry)reading.Geometries.Get(shape)!;
        reading.Geometries.Set(shape, geometry with { Guides = [geometry.Guides[0], geometry.Guides[1] with { Formula = new GuideFormula(GuideOperator.Value, V(9)) }] });

        XElement written = GeometryTreeHarness.Write(reading, out _);

        Assert.AreEqual(
            "<a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"val  7\"/></a:avLst><a:gdLst><a:gd name=\"g\" fmla=\"*/   w  1   2\"/><a:gd name=\"h2\" fmla=\"val 9\"/></a:gdLst><a:pathLst/></a:custGeom>",
            GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
    }

    [TestMethod]
    public void Write_AShapeWithPresetGeometry_GetsNoCustomGeometry()
    {
        (XElement spPr, _, _) = WriteGeometry(PresetGeometry.Create(PresetShape.Rectangle));

        Assert.IsNull(spPr.Element(XName.Get("custGeom", GeometryTreeHarness.A)));
        Assert.IsNotNull(spPr.Element(XName.Get("prstGeom", GeometryTreeHarness.A)));
    }

    // ---- what the read kept (FR-SHP-028) ----

    private const string WithPayloads =
        "<a:custGeom x=\"1\"><a:avLst k=\"1\"><a:gd name=\"a\" fmla=\"val 1\"/><a:zz/></a:avLst><f:early xmlns:f=\"urn:future\"/><a:gdLst/>"
        + "<a:rect l=\"1\" t=\"2\" r=\"3\" b=\"4\" extra=\"e\"><a:inner/></a:rect>"
        + "<a:pathLst p=\"2\"><a:path q=\"3\" fill=\"norm\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:weird/><a:close/></a:path><a:other/></a:pathLst><a:avLst/><a:late/></a:custGeom>";

    [TestMethod]
    public void Write_WhatTheReadKept_GoesBackWhereItWasAndTheShapeDoesNotWriteItAgain()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, WithPayloads));

        XElement written = GeometryTreeHarness.Write(reading, out string[] codes);

        XElement spPr = GeometryTreeHarness.ShapeProperties(written).Single();
        GeometryTreeHarness.AssertSameXml(
            GeometryTreeHarness.Parse(
                "<p:spPr><a:custGeom x=\"1\"><a:avLst k=\"1\"><a:gd name=\"a\" fmla=\"val 1\"/><a:zz/></a:avLst><f:early xmlns:f=\"urn:future\"/><a:gdLst/>"
                + "<a:rect l=\"1\" t=\"2\" r=\"3\" b=\"4\" extra=\"e\"><a:inner/></a:rect>"
                + "<a:pathLst p=\"2\"><a:path fill=\"norm\" q=\"3\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:weird/><a:close/></a:path><a:other/></a:pathLst><a:avLst/><a:late/></a:custGeom></p:spPr>")
                .Elements()
                .Single(),
            spPr,
            "p:spPr");
        Assert.AreEqual(string.Empty, string.Join(", ", codes));

        // The shape holds the payloads of the geometry and writes none of them itself: its own element has the two children it was read with and nothing else.
        XElement sp = written.Elements(XName.Get("sp", GeometryTreeHarness.P)).Single();
        Assert.AreEqual("nvSpPr|spPr", string.Join("|", sp.Elements().Select(static e => e.Name.LocalName)));
        Assert.AreEqual(1, spPr.Descendants(XName.Get("weird", GeometryTreeHarness.A)).Count());
        Assert.AreEqual(1, spPr.Descendants(XName.Get("late", GeometryTreeHarness.A)).Count());
    }

    [TestMethod]
    public void Write_APayloadThatTheShapeNoLongerHolds_IsLeftOut()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, WithPayloads));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        foreach (PreservedPayload payload in shape.Preserved.Where(static p => p.LocalName is "weird" or "late" or "x").ToArray())
        {
            Assert.IsTrue(shape.Preserved.Remove(payload));
        }

        XElement spPr = GeometryTreeHarness.ShapeProperties(GeometryTreeHarness.Write(reading, out _)).Single();

        Assert.AreEqual(0, spPr.Descendants(XName.Get("weird", GeometryTreeHarness.A)).Count());
        Assert.AreEqual(0, spPr.Descendants(XName.Get("late", GeometryTreeHarness.A)).Count());
        Assert.IsNull(spPr.Element(XName.Get("custGeom", GeometryTreeHarness.A))!.Attribute("x"));
        Assert.AreEqual(1, spPr.Descendants(XName.Get("other", GeometryTreeHarness.A)).Count());
    }

    [TestMethod]
    public void Write_PayloadsOfATextRectangleThatWasRemoved_AreNotWritten()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, WithPayloads));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        var geometry = (CustomGeometry)reading.Geometries.Get(shape)!;
        reading.Geometries.Set(shape, geometry with { TextRect = null });

        XElement spPr = GeometryTreeHarness.ShapeProperties(GeometryTreeHarness.Write(reading, out _)).Single();

        Assert.IsNull(spPr.Descendants(XName.Get("rect", GeometryTreeHarness.A)).FirstOrDefault());
        Assert.IsNull(spPr.Descendants(XName.Get("inner", GeometryTreeHarness.A)).FirstOrDefault(), "The payloads of the rectangle went with it, and the shape does not write them either.");
        Assert.AreEqual("nvSpPr|spPr", string.Join("|", spPr.Parent!.Elements().Select(static e => e.Name.LocalName)));
    }

    // ---- read, write, read ----

    public static IEnumerable<object[]> Fixtures =>
    [
        [CustomGeometryReaderTests.FullGeometry],
        [WithPayloads],
        ["<a:custGeom><a:pathLst/><a:rect l=\"1\" t=\"2\" r=\"3\" b=\"4\"/><a:cxnLst/><a:ahLst/><a:gdLst/><a:avLst/></a:custGeom>"],
        ["<a:custGeom><a:pathLst><a:path><a:close/></a:path></a:pathLst></a:custGeom>"],
        ["<a:custGeom><a:pathLst><a:path w=\"0\" h=\"5\" fill=\"norm\" stroke=\"true\"/><a:path extrusionOk=\"1\"/><a:path/><a:path stroke=\"0\" w=\"3\"/></a:pathLst></a:custGeom>"],
        ["<a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"val  7\"/></a:avLst><a:gdLst><a:gd name=\"g\" fmla=\"*/   w  1   2\"/></a:gdLst><a:pathLst/></a:custGeom>"],
        ["<a:custGeom><a:ahLst><a:ahXY gdRefX=\" adj1 \" gdRefY=\"\"><a:pos x=\"0\" y=\"0\"/></a:ahXY><a:ahPolar gdRefAng=\"adj2\"><a:pos x=\"0\" y=\"0\"/></a:ahPolar></a:ahLst><a:pathLst/></a:custGeom>"],
        ["<a:custGeom><a:pathLst><a:path><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo/><a:lnTo><a:pt x=\"1\" y=\"1\"/></a:lnTo></a:path><a:path w=\"3\"><a:close/></a:path></a:pathLst><a:rect l=\"1\" t=\"2\" r=\"3\" b=\"4\"/></a:custGeom>"],
    ];

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void ReadWriteRead_KeepsEverythingTheReadModels(string custGeom)
    {
        GeometryTreeHarness.Reading first = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, custGeom));
        XElement written = GeometryTreeHarness.Write(first, out string[] codes);
        Assert.AreEqual(string.Empty, string.Join(", ", codes));

        GeometryTreeHarness.Reading second = GeometryTreeHarness.Read(string.Concat(written.Elements(XName.Get("sp", GeometryTreeHarness.P))));
        XElement rewritten = GeometryTreeHarness.Write(second, out _);

        CustomGeometryRead a = ReadOf(first);
        CustomGeometryRead b = ReadOf(second);
        Assert.AreEqual(a.Geometry, b.Geometry, "The geometry.");
        Assert.AreEqual(a.Children, b.Children, "The children the file declared.");
        CollectionAssert.AreEqual(a.PathAttributes.ToArray(), b.PathAttributes.ToArray(), "The path attributes the file declared.");
        Assert.AreEqual(a.LimitExceeded, b.LimitExceeded);
        Assert.AreEqual(
            string.Join("|", a.Preserved.SelectMany(static e => e.Payloads.Select(p => e.Element + ":" + e.Index + ":" + p.LocalName))),
            string.Join("|", b.Preserved.SelectMany(static e => e.Payloads.Select(p => e.Element + ":" + e.Index + ":" + p.LocalName))),
            "What was kept, for each element.");
        GeometryTreeHarness.AssertSameXml(written, rewritten, "The second write is the first");
    }

    [TestMethod]
    public void Table_TransferMovesTheReadAndTheWriterUsesItForTheNewShape()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, "<a:custGeom><a:avLst/><a:pathLst/></a:custGeom>"));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        var other = new AutoShape { Name = "Other" };
        reading.Tree.Shapes.Add(other);

        reading.Geometries.Transfer(shape, other);

        Assert.IsFalse(reading.Geometries.TryGetCustomRead(shape, out _));
        Assert.IsTrue(reading.Geometries.TryGetCustomRead(other, out CustomGeometryRead read));
        Assert.AreEqual(CustomGeometryChildren.AdjustList | CustomGeometryChildren.PathList, read.Children);
        XElement[] properties = GeometryTreeHarness.ShapeProperties(GeometryTreeHarness.Write(reading, out _));
        Assert.AreEqual(string.Empty, GeometryTreeHarness.Content(properties[0]), "The first shape has no geometry now.");
        Assert.AreEqual("<a:custGeom><a:avLst/><a:pathLst/></a:custGeom>", GeometryTreeHarness.Content(properties[1]));
    }
}
