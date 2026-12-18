// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the reader of <c>a:custGeom</c> (T09.04.02, SR-SHP-052 to SR-SHP-059, TR-SHP-003): every element and attribute of <c>CT_CustomGeometry2D</c>, literals and guide references in every
/// <c>ST_AdjCoordinate</c> and <c>ST_AdjAngle</c> attribute, the original formula text, the malformed cases of TR-SHP-003 (unknown operators, wrong arity, unknown guides, forward references, cycles, out-of-range
/// literals), the elements that are damaged, the limits, what is preserved, and the side table. The expected values are written out from ECMA-376 Part 1 (section 20.1.9) and spec 09 sections 3.5 and 6.5,
/// not taken from the reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-052")]
[Requirement("SR-SHP-053")]
[Requirement("SR-SHP-054")]
[Requirement("SR-SHP-055")]
[Requirement("SR-SHP-056")]
[Requirement("SR-SHP-057")]
[Requirement("SR-SHP-058")]
[Requirement("SR-SHP-059")]
[Requirement("TR-SHP-003")]
public sealed class CustomGeometryReaderTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const long Bound = 1L << 40;

    private sealed class Run
    {
        public required CustomGeometryRead Read { get; init; }

        public CustomGeometry Geometry => Read.Geometry;

        public required Diagnostic[] Diagnostics { get; init; }

        public string[] Codes => [.. Diagnostics.Select(static d => d.Code.Value)];

        public required GroupShape Node { get; init; }

        public required string[] NextElements { get; init; }

        public int Count(string code)
        {
            return Diagnostics.Count(d => d.Code.Value == code);
        }

        public string Argument(string code, string name)
        {
            return Diagnostics.Single(d => d.Code.Value == code).Arguments.Single(a => a.Key == name).Value;
        }
    }

    private static Run Read(string custGeom, bool withRecorder = false, long? maxGuides = null, long? maxCommands = null)
    {
        string xml = "<p:spPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\">" + custGeom + "<a:ln/><a:effectLst/></p:spPr>";
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server;
        if (maxGuides is { } guides)
        {
            limits = limits with { MaxGeometryGuides = guides };
        }

        if (maxCommands is { } commands)
        {
            limits = limits with { MaxGeometryPathCommands = commands };
        }

        var scope = new OperationScope(limits, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var node = new GroupShape();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, node, scope);
        while (reader.Read() && !CustomGeometryReader.IsCustomGeometry(reader))
        {
        }

        CustomGeometryRead read = CustomGeometryReader.Read(context, reader, withRecorder ? recorder : null);
        var next = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1)
            {
                next.Add(reader.LocalName);
            }
        }

        recorder.Complete();
        return new Run
        {
            Read = read,
            Diagnostics = [.. sink.Diagnostics],
            Node = node,
            NextElements = [.. next],
        };
    }

    // A geometry with one path of the given commands and nothing else.
    private static Run ReadPath(string commands, bool withRecorder = false, long? maxCommands = null)
    {
        return Read("<a:custGeom><a:pathLst><a:path>" + commands + "</a:path></a:pathLst></a:custGeom>", withRecorder, maxCommands: maxCommands);
    }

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

    private static void AssertNoDiagnostics(Run run)
    {
        Assert.AreEqual(string.Empty, string.Join(", ", run.Codes), "No diagnostic is expected.");
    }

    private static void AssertSequence(IEnumerable<string> actual, params string[] expected)
    {
        Assert.AreEqual(string.Join("|", expected), string.Join("|", actual));
    }

    // ---- the elements and attributes of CT_CustomGeometry2D ----

    private const string FullGeometry =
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
        + "<a:path w=\"100\" h=\"200\" fill=\"lighten\" stroke=\"0\" extrusionOk=\"false\">"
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
    public void Read_EveryElementAndAttribute_MapsToTheModel()
    {
        Run run = Read(FullGeometry);
        CustomGeometry geometry = run.Geometry;

        AssertNoDiagnostics(run);
        Assert.AreEqual(
            CustomGeometryChildren.AdjustList | CustomGeometryChildren.GuideList | CustomGeometryChildren.HandleList | CustomGeometryChildren.SiteList | CustomGeometryChildren.TextRect | CustomGeometryChildren.PathList,
            run.Read.Children);
        Assert.IsFalse(run.Read.LimitExceeded);

        // a:avLst and a:gdLst (SR-SHP-053), in file order.
        AssertSequence(geometry.AdjustValues.Select(static g => g.Name + "=" + g.Formula.Text), "adj1=val 25000", "adj2=  val   -5 ");
        Assert.AreEqual(new GuideFormula(GuideOperator.Value, V(25_000)), geometry.AdjustValues[0].Formula);
        Assert.AreEqual(new GuideFormula(GuideOperator.Value, V(-5)), geometry.AdjustValues[1].Formula);
        AssertSequence(geometry.Guides.Select(static g => g.Name), "x1", "y1", "ang");
        Assert.AreEqual(new GuideFormula(GuideOperator.MultiplyDivide, G("w"), G("adj1"), V(100_000)), geometry.Guides[0].Formula);
        Assert.AreEqual(new GuideFormula(GuideOperator.AddSubtract, G("h"), V(0), G("adj2")), geometry.Guides[1].Formula);
        Assert.AreEqual(new GuideFormula(GuideOperator.Value, V(5_400_000)), geometry.Guides[2].Formula);

        // a:ahXY and a:ahPolar (SR-SHP-054, SR-SHP-055).
        Assert.HasCount(2, geometry.Handles);
        Assert.AreEqual(
            new XYHandle(Pt(G("x1"), G("t")), "adj1", V(0), V(100_000), "adj2", V(-10), G("x1")),
            geometry.Handles[0]);
        Assert.AreEqual(
            new PolarHandle(Pt(G("r"), G("vc")), "adj1", V(0), V(100_000), "adj2", V(0), G("ang")),
            geometry.Handles[1]);

        // a:cxn (SR-SHP-056).
        Assert.HasCount(2, geometry.ConnectionSites);
        Assert.AreEqual(new ConnectionSite(V(0), Pt(G("l"), G("t"))), geometry.ConnectionSites[0]);
        Assert.AreEqual(new ConnectionSite(G("ang"), Pt(G("x1"), V(100))), geometry.ConnectionSites[1]);

        // a:rect (SR-SHP-057).
        Assert.AreEqual(new GeometryTextRect(G("l"), G("t"), G("x1"), G("b")), geometry.TextRect);

        // a:path and its commands (SR-SHP-058, SR-SHP-059).
        Assert.HasCount(2, geometry.Paths);
        GeometryPath path = geometry.Paths[0];
        Assert.AreEqual(100L, path.Width);
        Assert.AreEqual(200L, path.Height);
        Assert.AreEqual(PathFillMode.Lighten, path.Fill);
        Assert.IsFalse(path.Stroke);
        Assert.IsFalse(path.ExtrusionOk);
        PathCommand[] expected =
        [
            new MoveToCommand(Pt(V(0), V(0))),
            new LineToCommand(Pt(G("x1"), V(-50))),
            new ArcToCommand(G("wd2"), G("hd2"), G("cd4"), V(5_400_000)),
            new QuadraticBezierToCommand(Pt(V(1), V(2)), Pt(V(3), G("y1"))),
            new CubicBezierToCommand(Pt(V(4), V(5)), Pt(V(6), V(7)), Pt(V(8), V(9))),
            new CloseCommand(),
        ];
        Assert.IsTrue(expected.SequenceEqual(path.Commands), "The commands are in file order.");
        Assert.AreEqual(
            new GeometryPath(0, 0, PathFillMode.Normal, stroke: true, extrusionOk: true, []),
            geometry.Paths[1],
            "A path without attributes or commands has the defaults of the schema.");

        Assert.IsTrue(geometry.TryValidate(out string? problem), problem);
        AssertSequence(run.NextElements, "ln", "effectLst");
        AssertSequence(run.Read.PathAttributes.Select(static a => a.ToString()), "Width, Height, Fill, Stroke, ExtrusionOk", "None");
    }

    [TestMethod]
    public void Read_FormulaText_IsKeptVerbatimUntilTheFormulaChanges()
    {
        Run run = Read(
            "<a:custGeom><a:avLst><a:gd name=\"a\" fmla=\"val   7\"/></a:avLst><a:gdLst><a:gd name=\"b\" fmla=\"*/  w   1    2\"/></a:gdLst><a:pathLst/></a:custGeom>");

        GuideFormula adjust = run.Geometry.AdjustValues.Single().Formula;
        GuideFormula guide = run.Geometry.Guides.Single().Formula;
        Assert.AreEqual("val   7", adjust.OriginalText);
        Assert.AreEqual("*/  w   1    2", guide.Text, "Unchanged text is written as read (FR-SHP-122).");
        Assert.AreEqual("*/ w 1 2", guide.ToString(), "The canonical form is single-spaced.");
        Assert.IsNull((guide with { B = V(3) }).OriginalText, "An edited formula has no original text.");
    }

    [TestMethod]
    public void Read_EmptyListsOfAFile_AreRememberedAsDeclared()
    {
        Run run = Read("<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst/></a:custGeom>");

        Assert.IsEmpty(run.Geometry.AdjustValues);
        Assert.IsEmpty(run.Geometry.Guides);
        Assert.IsEmpty(run.Geometry.Handles);
        Assert.IsEmpty(run.Geometry.ConnectionSites);
        Assert.IsEmpty(run.Geometry.Paths);
        Assert.AreEqual(new GeometryTextRect(G("l"), G("t"), G("r"), G("b")), run.Geometry.TextRect);
        Assert.AreEqual(
            CustomGeometryChildren.AdjustList | CustomGeometryChildren.GuideList | CustomGeometryChildren.HandleList | CustomGeometryChildren.SiteList | CustomGeometryChildren.TextRect | CustomGeometryChildren.PathList,
            run.Read.Children);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void Read_OnlyAPathList_HasNoOtherChildrenAndNoTextRectangle()
    {
        Run run = Read("<a:custGeom><a:pathLst><a:path/></a:pathLst></a:custGeom>");

        Assert.AreEqual(CustomGeometryChildren.PathList, run.Read.Children);
        Assert.IsNull(run.Geometry.TextRect);
        Assert.HasCount(1, run.Geometry.Paths);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void Read_ChildrenInAnyOrder_AreAllRead()
    {
        Run run = Read("<a:custGeom><a:pathLst><a:path w=\"4\"/></a:pathLst><a:rect l=\"1\" t=\"2\" r=\"3\" b=\"4\"/><a:gdLst><a:gd name=\"g\" fmla=\"val 1\"/></a:gdLst></a:custGeom>");

        Assert.AreEqual(4L, run.Geometry.Paths.Single().Width);
        Assert.AreEqual(new GeometryTextRect(V(1), V(2), V(3), V(4)), run.Geometry.TextRect);
        Assert.AreEqual("g", run.Geometry.Guides.Single().Name);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void Read_MissingPathList_ReportsPs0907AndHasNoPath()
    {
        Run run = Read("<a:custGeom><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/></a:custGeom>");

        Assert.IsEmpty(run.Geometry.Paths);
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("pathLst", run.Argument("PS0907", "reference"));
        Assert.AreEqual(CustomGeometryChildren.TextRect, run.Read.Children);
    }

    [TestMethod]
    public void Read_AnEmptyElement_IsAGeometryWithoutPathsAndTheReaderMovesOn()
    {
        Run run = Read("<a:custGeom/>");

        Assert.IsEmpty(run.Geometry.Paths);
        Assert.AreEqual(CustomGeometryChildren.None, run.Read.Children);
        AssertSequence(run.Codes, "PS0907");
        AssertSequence(run.NextElements, "ln", "effectLst");
    }

    // ---- literals and guide references (ST_AdjCoordinate, ST_AdjAngle) ----

    [TestMethod]
    [DataRow("5", false, 5L, null)]
    [DataRow("-5", false, -5L, null)]
    [DataRow("+3", false, 3L, null)]
    [DataRow("0", false, 0L, null)]
    [DataRow("1099511627776", false, Bound, null)]
    [DataRow("-1099511627776", false, -Bound, null)]
    [DataRow("w", false, 0L, "w")]
    [DataRow("3cd4", false, 0L, "3cd4")]
    [DataRow("adj1", false, 0L, "adj1")]
    [DataRow("  7  ", false, 7L, null)]
    [DataRow("5400000", true, 5_400_000L, null)]
    [DataRow("-2147483648", true, -2_147_483_648L, null)]
    [DataRow("2147483647", true, 2_147_483_647L, null)]
    [DataRow("cd4", true, 0L, "cd4")]
    public void Read_LiteralsAndGuideReferences_AreDistinguishedInCoordinatesAndAngles(string text, bool angle, long literal, string? guide)
    {
        // adj1 is defined so that a reference to it is not reported; the others are built-in guides.
        string geometry = angle
            ? "<a:custGeom><a:gdLst><a:gd name=\"adj1\" fmla=\"val 0\"/></a:gdLst><a:pathLst><a:path><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:arcTo wR=\"1\" hR=\"2\" stAng=\"" + text + "\" swAng=\"" + text + "\"/></a:path></a:pathLst></a:custGeom>"
            : "<a:custGeom><a:gdLst><a:gd name=\"adj1\" fmla=\"val 0\"/></a:gdLst><a:pathLst><a:path><a:moveTo><a:pt x=\"" + text + "\" y=\"" + text + "\"/></a:moveTo></a:path></a:pathLst></a:custGeom>";
        Run run = Read(geometry);

        GeometryValue expected = guide is null ? V(literal) : G(guide);
        PathCommand[] commands = [.. run.Geometry.Paths.Single().Commands];
        if (angle)
        {
            Assert.AreEqual(new ArcToCommand(V(1), V(2), expected, expected), commands[1]);
        }
        else
        {
            Assert.AreEqual(new MoveToCommand(Pt(expected, expected)), commands[0]);
        }

        Assert.AreEqual(guide is null, expected.IsLiteral);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void Read_GuideReferencesInPointsAndArcs_KeepTheirNames()
    {
        Run run = Read(
            "<a:custGeom><a:pathLst><a:path><a:moveTo><a:pt x=\"l\" y=\"t\"/></a:moveTo><a:arcTo wR=\"wd2\" hR=\"hd2\" stAng=\"cd4\" swAng=\"cd2\"/>"
            + "<a:cubicBezTo><a:pt x=\"hc\" y=\"vc\"/><a:pt x=\"r\" y=\"b\"/><a:pt x=\"ss\" y=\"w\"/></a:cubicBezTo></a:path></a:pathLst></a:custGeom>");

        PathCommand[] commands = [.. run.Geometry.Paths.Single().Commands];
        Assert.AreEqual(new MoveToCommand(Pt(G("l"), G("t"))), commands[0]);
        Assert.AreEqual(new ArcToCommand(G("wd2"), G("hd2"), G("cd4"), G("cd2")), commands[1]);
        Assert.AreEqual(new CubicBezierToCommand(Pt(G("hc"), G("vc")), Pt(G("r"), G("b")), Pt(G("ss"), G("w"))), commands[2]);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    [DataRow("1099511627777", Bound)]
    [DataRow("-1099511627777", -Bound)]
    [DataRow("99999999999999999999", Bound)]
    [DataRow("-99999999999999999999", -Bound)]
    public void Read_CoordinateLiteralBeyondTheModel_IsLimitedAndReported(string text, long expected)
    {
        Run run = ReadPath("<a:moveTo><a:pt x=\"" + text + "\" y=\"0\"/></a:moveTo>");

        Assert.AreEqual(new MoveToCommand(Pt(V(expected), V(0))), run.Geometry.Paths.Single().Commands.Single());
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("x", run.Argument("PS0907", "reference"));
        StringAssert.Contains(run.Argument("PS0907", "guide"), "path 0, command 0 (moveTo)");
        Assert.IsTrue(run.Geometry.TryValidate(out _), "A limited literal is one that the model can hold.");
    }

    [TestMethod]
    [DataRow("2147483648", 2_147_483_647L)]
    [DataRow("-2147483649", -2_147_483_648L)]
    [DataRow("9999999999999", 2_147_483_647L)]
    public void Read_AngleLiteralBeyondThirtyTwoBits_IsLimitedAndReported(string text, long expected)
    {
        Run run = ReadPath("<a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:arcTo wR=\"1\" hR=\"1\" stAng=\"0\" swAng=\"" + text + "\"/>");

        Assert.AreEqual(new ArcToCommand(V(1), V(1), V(0), V(expected)), run.Geometry.Paths.Single().Commands[1]);
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("swAng", run.Argument("PS0907", "reference"));
    }

    [TestMethod]
    public void Read_EmptyAndUnusableValues_ReadAsZeroAndReport()
    {
        Run empty = ReadPath("<a:moveTo><a:pt x=\"\" y=\"0\"/></a:moveTo>");
        Run badName = ReadPath("<a:moveTo><a:pt x=\"caf\u00e9\" y=\"0\"/></a:moveTo>");

        Assert.AreEqual(new MoveToCommand(Pt(V(0), V(0))), empty.Geometry.Paths.Single().Commands.Single());
        AssertSequence(empty.Codes, "PS0907");
        Assert.AreEqual(new MoveToCommand(Pt(V(0), V(0))), badName.Geometry.Paths.Single().Commands.Single());
        AssertSequence(badName.Codes, "PS0907");
        StringAssert.Contains(badName.Argument("PS0907", "reason"), "printable ASCII");
    }

    // ---- the path (SR-SHP-058) ----

    [TestMethod]
    public void Read_PathWithoutAttributes_HasTheDefaultsAndDeclaresNone()
    {
        Run run = Read("<a:custGeom><a:pathLst><a:path/></a:pathLst></a:custGeom>");

        GeometryPath path = run.Geometry.Paths.Single();
        Assert.AreEqual(0L, path.Width);
        Assert.AreEqual(0L, path.Height);
        Assert.AreEqual(PathFillMode.Normal, path.Fill);
        Assert.IsTrue(path.Stroke);
        Assert.IsTrue(path.ExtrusionOk);
        Assert.AreEqual(DeclaredPathAttributes.None, run.Read.PathAttributes.Single());
    }

    [TestMethod]
    public void Read_PathAttributesWrittenAtTheirDefault_AreDeclared()
    {
        Run run = Read("<a:custGeom><a:pathLst><a:path w=\"0\" h=\"0\" fill=\"norm\" stroke=\"1\" extrusionOk=\"true\"/><a:path stroke=\"false\"/><a:path w=\"7\"/></a:pathLst></a:custGeom>");

        GeometryPath[] paths = [.. run.Geometry.Paths];
        Assert.AreEqual(
            DeclaredPathAttributes.Width | DeclaredPathAttributes.Height | DeclaredPathAttributes.Fill | DeclaredPathAttributes.Stroke | DeclaredPathAttributes.ExtrusionOk,
            run.Read.PathAttributes[0]);
        Assert.AreEqual(DeclaredPathAttributes.Stroke, run.Read.PathAttributes[1]);
        Assert.IsFalse(paths[1].Stroke);
        Assert.IsTrue(paths[1].ExtrusionOk);
        Assert.AreEqual(DeclaredPathAttributes.Width, run.Read.PathAttributes[2]);
        Assert.AreEqual(7L, paths[2].Width);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    [DataRow("none", PathFillMode.None)]
    [DataRow("norm", PathFillMode.Normal)]
    [DataRow("lighten", PathFillMode.Lighten)]
    [DataRow("lightenLess", PathFillMode.LightenLess)]
    [DataRow("darken", PathFillMode.Darken)]
    [DataRow("darkenLess", PathFillMode.DarkenLess)]
    public void Read_EveryFillToken_MapsToItsMode(string token, PathFillMode expected)
    {
        Run run = Read("<a:custGeom><a:pathLst><a:path fill=\"" + token + "\"/></a:pathLst></a:custGeom>");

        Assert.AreEqual(expected, run.Geometry.Paths.Single().Fill);
        Assert.AreEqual(DeclaredPathAttributes.Fill, run.Read.PathAttributes.Single());
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void Read_FillTokenOutsideTheType_ReportsPs1002ReadsNormalAndKeepsTheAttribute()
    {
        Run run = Read("<a:custGeom><a:pathLst><a:path fill=\"Norm\"/></a:pathLst></a:custGeom>", withRecorder: true);

        Assert.AreEqual(PathFillMode.Normal, run.Geometry.Paths.Single().Fill);
        Assert.AreEqual(DeclaredPathAttributes.None, run.Read.PathAttributes.Single(), "The token is not a mode, so the mode is not declared.");
        AssertSequence(run.Codes, "PS1002");
        PreservedPayload kept = run.Read.PreservedOf(CustomGeometryElement.Path, 0).Single();
        Assert.AreEqual(PreservedKind.Attribute, kept.Kind);
        Assert.AreEqual("fill", kept.LocalName);
        Assert.AreEqual("Norm", kept.Text);
    }

    [TestMethod]
    public void Read_PathExtentsAndBooleansOutsideTheirTypes_UseTheDefaultsOrClamp()
    {
        Run run = Read("<a:custGeom><a:pathLst><a:path w=\"-5\" h=\"27273042316901\" stroke=\"maybe\"/></a:pathLst></a:custGeom>");

        GeometryPath path = run.Geometry.Paths.Single();
        Assert.AreEqual(0L, path.Width, "ST_PositiveCoordinate has no negative values.");
        Assert.AreEqual(27_273_042_316_900L, path.Height, "The largest ST_PositiveCoordinate.");
        Assert.IsTrue(path.Stroke);
        Assert.AreEqual(DeclaredPathAttributes.Width | DeclaredPathAttributes.Height, run.Read.PathAttributes.Single());
        Assert.IsTrue(run.Codes.Contains("PS0411"), "A clamped extent is reported by the value reader.");
        Assert.IsTrue(run.Codes.Contains("PS0414"), "An invalid boolean is reported by the value reader.");
        Assert.AreEqual(0, run.Count("PS0907"));
    }

    // ---- malformed formulas (TR-SHP-003) ----

    [TestMethod]
    [DataRow("bogus 1")]
    [DataRow("*/ w 1")]
    [DataRow("*/ w 1 2 3")]
    [DataRow("abs 1 2")]
    [DataRow("val")]
    [DataRow("val 1099511627777")]
    [DataRow("val -1099511627777")]
    [DataRow("+- w 0 99999999999999999999")]
    [DataRow("")]
    [DataRow("   ")]
    public void Read_FormulaThatDoesNotParse_ReportsPs0907AndIsNotDeclared(string formula)
    {
        foreach (string list in new[] { "avLst", "gdLst" })
        {
            Run run = Read("<a:custGeom><a:" + list + "><a:gd name=\"good\" fmla=\"val 1\"/><a:gd name=\"bad\" fmla=\"" + formula + "\"/><a:gd name=\"after\" fmla=\"val 2\"/></a:" + list + "><a:pathLst/></a:custGeom>");

            IReadOnlyList<GeometryGuide> declared = list == "avLst" ? run.Geometry.AdjustValues : run.Geometry.Guides;
            AssertSequence(declared.Select(static g => g.Name), "good", "after");
            AssertSequence(run.Codes, "PS0907");
            Assert.AreEqual("bad", run.Argument("PS0907", "guide"), formula);
            Assert.AreEqual(1, run.Diagnostics.Single().Arguments.Count(static a => a.Key == "reason"));
        }
    }

    [TestMethod]
    public void Read_FormulaAtTheLiteralBound_IsAccepted()
    {
        Run run = Read("<a:custGeom><a:gdLst><a:gd name=\"a\" fmla=\"val 1099511627776\"/><a:gd name=\"b\" fmla=\"val -1099511627776\"/></a:gdLst><a:pathLst/></a:custGeom>");

        Assert.AreEqual(new GuideFormula(GuideOperator.Value, V(Bound)), run.Geometry.Guides[0].Formula);
        Assert.AreEqual(new GuideFormula(GuideOperator.Value, V(-Bound)), run.Geometry.Guides[1].Formula);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void Read_GuideWithoutNameOrFormula_IsReportedOncePerElement()
    {
        Run run = Read("<a:custGeom><a:gdLst><a:gd fmla=\"val 3\"/><a:gd name=\"x\"/><a:gd name=\"\" fmla=\"val 5\"/><a:gd name=\"ok\" fmla=\"val 1\"/></a:gdLst><a:pathLst/></a:custGeom>");

        AssertSequence(run.Geometry.Guides.Select(static g => g.Name), "ok");
        Assert.AreEqual(3, run.Count("PS0907"));
    }

    // ---- malformed references (TR-SHP-003, FR-SHP-120) ----

    [TestMethod]
    public void Read_ReferenceToAnUnknownGuide_IsKeptAndReported()
    {
        Run run = Read("<a:custGeom><a:gdLst><a:gd name=\"a\" fmla=\"val nope\"/></a:gdLst><a:pathLst/></a:custGeom>");

        Assert.AreEqual(new GuideFormula(GuideOperator.Value, G("nope")), run.Geometry.Guides.Single().Formula);
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("a", run.Argument("PS0907", "guide"));
        Assert.AreEqual("nope", run.Argument("PS0907", "reference"));
        StringAssert.Contains(run.Argument("PS0907", "reason"), "neither built in nor defined");
    }

    [TestMethod]
    public void Read_ForwardReference_IsReportedAndTheGuideIsKept()
    {
        Run run = Read("<a:custGeom><a:gdLst><a:gd name=\"g1\" fmla=\"val g2\"/><a:gd name=\"g2\" fmla=\"val 1\"/></a:gdLst><a:pathLst/></a:custGeom>");

        Assert.HasCount(2, run.Geometry.Guides);
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("g1", run.Argument("PS0907", "guide"));
        Assert.AreEqual("g2", run.Argument("PS0907", "reference"));
        StringAssert.Contains(run.Argument("PS0907", "reason"), "defined after it");
    }

    [TestMethod]
    public void Read_SelfReference_IsReported()
    {
        Run run = Read("<a:custGeom><a:gdLst><a:gd name=\"a\" fmla=\"+- a 1 0\"/></a:gdLst><a:pathLst/></a:custGeom>");

        AssertSequence(run.Codes, "PS0907");
        StringAssert.Contains(run.Argument("PS0907", "reason"), "refers to itself");
    }

    [TestMethod]
    public void Read_Cycle_ShowsAsAForwardReferenceOfItsFirstGuide()
    {
        Run run = Read("<a:custGeom><a:gdLst><a:gd name=\"g1\" fmla=\"val g2\"/><a:gd name=\"g2\" fmla=\"val g3\"/><a:gd name=\"g3\" fmla=\"val g1\"/></a:gdLst><a:pathLst/></a:custGeom>");

        Assert.HasCount(3, run.Geometry.Guides, "The guides stay in the geometry; the evaluation sets the invalid ones to 0.");
        Assert.AreEqual(2, run.Count("PS0907"), "g1 and g2 refer forward; g3 refers back to g1, which is defined.");
        AssertSequence(run.Diagnostics.OrderBy(static d => d.Arguments.Single(static a => a.Key == "guide").Value, StringComparer.Ordinal).Select(static d => d.Arguments.Single(static a => a.Key == "guide").Value), "g1", "g2");
    }

    [TestMethod]
    public void Read_AdjustValueThatRefersToAnotherAdjustValue_IsReported()
    {
        Run run = Read("<a:custGeom><a:avLst><a:gd name=\"a1\" fmla=\"val 1\"/><a:gd name=\"a2\" fmla=\"val a1\"/><a:gd name=\"a3\" fmla=\"*/ w 1 2\"/></a:avLst><a:pathLst/></a:custGeom>");

        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("a2", run.Argument("PS0907", "guide"));
        StringAssert.Contains(run.Argument("PS0907", "reason"), "built-in guides only");
    }

    [TestMethod]
    public void Read_ValidReferences_ReportNothing()
    {
        Run run = Read(
            "<a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"val 5\"/></a:avLst><a:gdLst><a:gd name=\"w\" fmla=\"val 9\"/><a:gd name=\"a\" fmla=\"*/ w adj 100\"/><a:gd name=\"b\" fmla=\"+- a ss adj\"/></a:gdLst>"
            + "<a:ahLst><a:ahXY gdRefX=\"nothing\" minX=\"b\"><a:pos x=\"a\" y=\"vc\"/></a:ahXY></a:ahLst><a:pathLst><a:path><a:moveTo><a:pt x=\"b\" y=\"adj\"/></a:moveTo></a:path></a:pathLst></a:custGeom>");

        Assert.HasCount(2, run.Geometry.Guides.Where(static g => g.Name is "a" or "b").ToArray());
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void Read_UnknownNamesInPathsHandlesSitesAndTheTextRectangle_AreReportedOncePerName()
    {
        Run run = Read(
            "<a:custGeom><a:ahLst><a:ahXY minX=\"hMin\"><a:pos x=\"0\" y=\"hPos\"/></a:ahXY><a:ahPolar maxAng=\"hAng\"><a:pos x=\"0\" y=\"0\"/></a:ahPolar></a:ahLst>"
            + "<a:cxnLst><a:cxn ang=\"sAng\"><a:pos x=\"sX\" y=\"0\"/></a:cxn></a:cxnLst><a:rect l=\"tl\" t=\"0\" r=\"0\" b=\"0\"/>"
            + "<a:pathLst><a:path><a:moveTo><a:pt x=\"zz\" y=\"zz\"/></a:moveTo><a:lnTo><a:pt x=\"zz\" y=\"0\"/></a:lnTo><a:arcTo wR=\"aw\" hR=\"1\" stAng=\"as\" swAng=\"0\"/>"
            + "<a:quadBezTo><a:pt x=\"q1\" y=\"0\"/><a:pt x=\"0\" y=\"q2\"/></a:quadBezTo><a:cubicBezTo><a:pt x=\"c1\" y=\"0\"/><a:pt x=\"c2\" y=\"0\"/><a:pt x=\"c3\" y=\"0\"/></a:cubicBezTo></a:path></a:pathLst></a:custGeom>");

        string[] names = [.. run.Diagnostics.Select(static d => d.Arguments.Single(static a => a.Key == "reference").Value).Order(StringComparer.Ordinal)];
        AssertSequence(names, "as", "aw", "c1", "c2", "c3", "hAng", "hMin", "hPos", "q1", "q2", "sAng", "sX", "tl", "zz");
        Assert.IsTrue(run.Codes.All(static c => c == "PS0907"));
    }

    [TestMethod]
    public void Read_ReferenceToAShadowedBuiltIn_IsValid()
    {
        Run run = Read("<a:custGeom><a:gdLst><a:gd name=\"w\" fmla=\"val 5\"/><a:gd name=\"x\" fmla=\"*/ w 1 1\"/></a:gdLst><a:pathLst/></a:custGeom>");

        Assert.HasCount(2, run.Geometry.Guides);
        AssertNoDiagnostics(run);
    }

    // ---- damaged elements ----

    [TestMethod]
    public void Read_TextRectangleWithAMissingEdge_IsNotModeledAndIsKept()
    {
        Run run = Read("<a:custGeom><a:rect l=\"l\" t=\"t\" r=\"r\"/><a:pathLst/></a:custGeom>", withRecorder: true);

        Assert.IsNull(run.Geometry.TextRect);
        Assert.AreEqual(CustomGeometryChildren.PathList, run.Read.Children);
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("b", run.Argument("PS0907", "reference"));
        PreservedPayload kept = run.Read.PreservedOf(CustomGeometryElement.Geometry).Single();
        Assert.AreEqual("rect", kept.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), kept.Anchor);
    }

    [TestMethod]
    public void Read_SecondTextRectangle_IsKeptAndTheFirstWins()
    {
        Run run = Read("<a:custGeom><a:rect l=\"1\" t=\"1\" r=\"1\" b=\"1\"/><a:rect l=\"2\" t=\"2\" r=\"2\" b=\"2\"/><a:pathLst/></a:custGeom>", withRecorder: true);

        Assert.AreEqual(new GeometryTextRect(V(1), V(1), V(1), V(1)), run.Geometry.TextRect);
        PreservedPayload second = run.Read.PreservedOf(CustomGeometryElement.Geometry).Single();
        Assert.AreEqual("rect", second.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), second.Anchor);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void Read_ConnectionSiteWithoutAngle_IsNotModeledAndIsKept()
    {
        Run run = Read(
            "<a:custGeom><a:cxnLst><a:cxn ang=\"0\"><a:pos x=\"0\" y=\"0\"/></a:cxn><a:cxn><a:pos x=\"1\" y=\"1\"/></a:cxn><a:cxn ang=\"5\"><a:pos x=\"2\" y=\"2\"/></a:cxn></a:cxnLst><a:pathLst/></a:custGeom>",
            withRecorder: true);

        Assert.HasCount(2, run.Geometry.ConnectionSites);
        Assert.AreEqual(V(5), run.Geometry.ConnectionSites[1].Angle);
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("ang", run.Argument("PS0907", "reference"));
        StringAssert.Contains(run.Argument("PS0907", "guide"), "connection site 1");
        PreservedPayload kept = run.Read.PreservedOf(CustomGeometryElement.SiteList).Single();
        Assert.AreEqual("cxn", kept.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), kept.Anchor, "One site is modeled before it.");
    }

    [TestMethod]
    public void Read_ArcWithAMissingAttribute_IsNotModeledAndIsKept()
    {
        Run run = ReadPath("<a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:arcTo wR=\"1\" hR=\"1\" stAng=\"0\"/><a:close/>", withRecorder: true);

        Assert.IsTrue(new PathCommand[] { new MoveToCommand(Pt(V(0), V(0))), new CloseCommand() }.SequenceEqual(run.Geometry.Paths.Single().Commands));
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("swAng", run.Argument("PS0907", "reference"));
        PreservedPayload kept = run.Read.PreservedOf(CustomGeometryElement.Path, 0).Single();
        Assert.AreEqual("arcTo", kept.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), kept.Anchor);
    }

    [TestMethod]
    public void Read_PointWithoutACoordinate_DropsTheCommandAndKeepsTheRest()
    {
        Run run = ReadPath("<a:moveTo><a:pt x=\"1\" y=\"1\"/></a:moveTo><a:lnTo><a:pt x=\"2\"/></a:lnTo><a:lnTo><a:pt x=\"3\" y=\"3\"/></a:lnTo>");

        Assert.IsTrue(
            new PathCommand[] { new MoveToCommand(Pt(V(1), V(1))), new LineToCommand(Pt(V(3), V(3))) }.SequenceEqual(run.Geometry.Paths.Single().Commands),
            "The shape loads without the damaged command.");
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("y", run.Argument("PS0907", "reference"));
        StringAssert.Contains(run.Argument("PS0907", "guide"), "path 0, command 1 (lnTo)");
    }

    [TestMethod]
    [DataRow("<a:moveTo/>")]
    [DataRow("<a:moveTo><a:pt x=\"0\" y=\"0\"/><a:pt x=\"1\" y=\"1\"/></a:moveTo>")]
    [DataRow("<a:lnTo/>")]
    [DataRow("<a:quadBezTo><a:pt x=\"0\" y=\"0\"/></a:quadBezTo>")]
    [DataRow("<a:quadBezTo><a:pt x=\"0\" y=\"0\"/><a:pt x=\"0\" y=\"0\"/><a:pt x=\"0\" y=\"0\"/></a:quadBezTo>")]
    [DataRow("<a:cubicBezTo><a:pt x=\"0\" y=\"0\"/><a:pt x=\"0\" y=\"0\"/></a:cubicBezTo>")]
    [DataRow("<a:cubicBezTo><a:pt x=\"0\" y=\"0\"/><a:pt x=\"0\" y=\"0\"/><a:pt x=\"0\" y=\"0\"/><a:pt x=\"0\" y=\"0\"/></a:cubicBezTo>")]
    [DataRow("<a:cubicBezTo><a:other x=\"0\" y=\"0\"/></a:cubicBezTo>")]
    public void Read_CommandWithTheWrongNumberOfPoints_IsReportedAndDropped(string command)
    {
        Run run = ReadPath("<a:moveTo><a:pt x=\"9\" y=\"9\"/></a:moveTo>" + command + "<a:close/>");

        Assert.IsTrue(new PathCommand[] { new MoveToCommand(Pt(V(9), V(9))), new CloseCommand() }.SequenceEqual(run.Geometry.Paths.Single().Commands), command);
        AssertSequence(run.Codes, "PS0907");
        AssertSequence(run.NextElements, "ln", "effectLst");
    }

    [TestMethod]
    public void Read_HandleWithoutAPositionOrWithTwo_IsReportedAndDropped()
    {
        Run run = Read(
            "<a:custGeom><a:ahLst><a:ahXY gdRefX=\"a\"/><a:ahPolar><a:pos x=\"0\" y=\"0\"/><a:pos x=\"1\" y=\"1\"/></a:ahPolar><a:ahXY><a:pos x=\"7\" y=\"8\"/></a:ahXY></a:ahLst><a:pathLst/></a:custGeom>");

        var handle = (XYHandle)run.Geometry.Handles.Single();
        Assert.AreEqual(Pt(V(7), V(8)), handle.Position);
        Assert.AreEqual(2, run.Count("PS0907"), "One report for each handle that is dropped.");
    }

    [TestMethod]
    public void Read_HandleNames_AreNamesOfAdjustValuesAndUnusableOnesAreDropped()
    {
        Run run = Read(
            "<a:custGeom><a:ahLst><a:ahXY gdRefX=\" adj1 \" gdRefY=\"\"><a:pos x=\"0\" y=\"0\"/></a:ahXY><a:ahPolar gdRefR=\"caf\u00e9\" gdRefAng=\"adj2\"><a:pos x=\"0\" y=\"0\"/></a:ahPolar></a:ahLst><a:pathLst/></a:custGeom>");

        var xy = (XYHandle)run.Geometry.Handles[0];
        var polar = (PolarHandle)run.Geometry.Handles[1];
        Assert.AreEqual("adj1", xy.GuideX);
        Assert.IsNull(xy.GuideY);
        Assert.IsNull(polar.GuideRadius);
        Assert.AreEqual("adj2", polar.GuideAngle);
        Assert.IsNull(xy.MinX);
        Assert.AreEqual(2, run.Count("PS0907"));
    }

    [TestMethod]
    public void Read_ReaderAfterADamagedElement_StillReadsTheNextOnes()
    {
        Run run = Read(
            "<a:custGeom><a:pathLst><a:path><a:moveTo/><a:lnTo><a:pt x=\"1\" y=\"1\"/></a:lnTo></a:path><a:path w=\"3\"><a:close/></a:path></a:pathLst><a:rect l=\"1\" t=\"2\" r=\"3\" b=\"4\"/></a:custGeom>");

        Assert.HasCount(2, run.Geometry.Paths);
        Assert.AreEqual(3L, run.Geometry.Paths[1].Width);
        Assert.IsNotNull(run.Geometry.TextRect);
        AssertSequence(run.NextElements, "ln", "effectLst");
    }

    // ---- limits (FR-SHP-303) ----

    [TestMethod]
    public void Read_MoreGuidesThanTheLimit_DeclaresTheLimitReportsOnceAndKeepsTheRest()
    {
        Run run = Read(
            "<a:custGeom><a:avLst><a:gd name=\"a1\" fmla=\"val 1\"/><a:gd name=\"a2\" fmla=\"val 2\"/></a:avLst><a:gdLst><a:gd name=\"g1\" fmla=\"val a1\"/><a:gd name=\"g2\" fmla=\"val 4\"/><a:gd name=\"g3\" fmla=\"val 5\"/></a:gdLst><a:pathLst/></a:custGeom>",
            withRecorder: true,
            maxGuides: 3);

        AssertSequence(run.Geometry.AdjustValues.Select(static g => g.Name), "a1", "a2");
        AssertSequence(run.Geometry.Guides.Select(static g => g.Name), "g1");
        Assert.IsTrue(run.Read.LimitExceeded);
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("MaxGeometryGuides", run.Argument("PS0907", "reference"));
        PreservedPayload[] kept = [.. run.Read.PreservedOf(CustomGeometryElement.GuideList)];
        Assert.HasCount(2, kept);
        Assert.AreEqual("g2", (string?)XElement.Parse(kept[0].Text!).Attribute("name"));
        Assert.AreEqual("g3", (string?)XElement.Parse(kept[1].Text!).Attribute("name"));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), kept[0].Anchor);
    }

    [TestMethod]
    public void Read_GuidesAtTheLimit_AreNotExceeded()
    {
        Run run = Read("<a:custGeom><a:gdLst><a:gd name=\"g1\" fmla=\"val 1\"/><a:gd name=\"g2\" fmla=\"val 2\"/></a:gdLst><a:pathLst/></a:custGeom>", maxGuides: 2);

        Assert.HasCount(2, run.Geometry.Guides);
        Assert.IsFalse(run.Read.LimitExceeded);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void Read_MoreCommandsThanTheLimit_KeepsTheFirstOnesAndPreservesTheRest()
    {
        Run run = Read(
            "<a:custGeom><a:pathLst><a:path><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"1\" y=\"1\"/></a:lnTo></a:path><a:path><a:lnTo><a:pt x=\"2\" y=\"2\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>",
            withRecorder: true,
            maxCommands: 3);

        Assert.AreEqual(2, run.Geometry.Paths[0].Commands.Count);
        AssertSequence(run.Geometry.Paths[1].Commands.Select(static c => c.GetType().Name), "LineToCommand");
        Assert.IsTrue(run.Read.LimitExceeded);
        AssertSequence(run.Codes, "PS0907");
        Assert.AreEqual("MaxGeometryPathCommands", run.Argument("PS0907", "reference"));
        PreservedPayload kept = run.Read.PreservedOf(CustomGeometryElement.Path, 1).Single();
        Assert.AreEqual("close", kept.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), kept.Anchor);
    }

    [TestMethod]
    public void Read_ALimitedGeometry_ReportsNoReferenceFaultsThatTheLimitCaused()
    {
        Run run = Read(
            "<a:custGeom><a:gdLst><a:gd name=\"g1\" fmla=\"val 1\"/><a:gd name=\"g2\" fmla=\"val 2\"/></a:gdLst><a:pathLst><a:path><a:moveTo><a:pt x=\"g2\" y=\"0\"/></a:moveTo></a:path></a:pathLst></a:custGeom>",
            maxGuides: 1);

        Assert.IsTrue(run.Read.LimitExceeded);
        AssertSequence(run.Codes, "PS0907");
    }

    // ---- preservation ----

    [TestMethod]
    public void Read_WithARecorder_KeepsWhatTheModelCannotHoldAtTheElementThatHadIt()
    {
        Run run = Read(
            "<a:custGeom x=\"1\"><a:avLst k=\"1\"><a:gd name=\"a\" fmla=\"val 1\"/><a:zz/></a:avLst><f:early xmlns:f=\"urn:future\"/><a:gdLst/>"
            + "<a:pathLst p=\"2\"><a:path q=\"3\" fill=\"norm\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:weird/><a:close/></a:path><a:other/></a:pathLst><a:avLst/><a:late/></a:custGeom>",
            withRecorder: true);

        PreservedPayload[] geometry = [.. run.Read.PreservedOf(CustomGeometryElement.Geometry)];
        AssertSequence(geometry.Select(static p => p.LocalName), "x", "early", "avLst", "late");
        Assert.AreEqual(PreservedKind.Attribute, geometry[0].Kind);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), geometry[1].Anchor, "a:avLst is a known child before it.");
        Assert.AreEqual(PreservedAnchor.BeforeChild(3), geometry[2].Anchor, "a:avLst, a:gdLst and a:pathLst are known children before the second a:avLst.");
        Assert.AreEqual(PreservedAnchor.BeforeChild(3), geometry[3].Anchor);

        PreservedPayload[] adjust = [.. run.Read.PreservedOf(CustomGeometryElement.AdjustList)];
        AssertSequence(adjust.Select(static p => p.LocalName), "k", "zz");
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), adjust[1].Anchor);

        AssertSequence(run.Read.PreservedOf(CustomGeometryElement.GuideList).Select(static p => p.LocalName));

        PreservedPayload[] list = [.. run.Read.PreservedOf(CustomGeometryElement.PathList)];
        AssertSequence(list.Select(static p => p.LocalName), "p", "other");
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), list[1].Anchor);

        PreservedPayload[] path = [.. run.Read.PreservedOf(CustomGeometryElement.Path, 0)];
        AssertSequence(path.Select(static p => p.LocalName), "q", "weird");
        Assert.AreEqual("3", path[0].Text);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), path[1].Anchor, "a:moveTo is the known command before it.");

        Assert.AreEqual(4 + 2 + 2 + 2, run.Node.Preserved.Count, "The node that owns the geometry holds the same payloads.");
        Assert.AreEqual(4, run.Read.Preserved.Length);
        Assert.AreEqual(0, run.Count("PS0907"));
    }

    [TestMethod]
    public void Read_WithARecorder_KeepsAttributesAndChildrenOfTheTextRectangleAndTheLists()
    {
        Run run = Read(
            "<a:custGeom><a:rect l=\"1\" t=\"1\" r=\"1\" b=\"1\" extra=\"e\"><a:inner/></a:rect><a:ahLst><a:other/><a:ahXY><a:pos x=\"0\" y=\"0\"/></a:ahXY></a:ahLst><a:cxnLst><a:other/></a:cxnLst><a:pathLst/></a:custGeom>",
            withRecorder: true);

        AssertSequence(run.Read.PreservedOf(CustomGeometryElement.TextRect).Select(static p => p.LocalName), "extra", "inner");
        PreservedPayload[] handles = [.. run.Read.PreservedOf(CustomGeometryElement.HandleList)];
        AssertSequence(handles.Select(static p => p.LocalName), "other");
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), handles[0].Anchor);
        Assert.AreEqual(1, run.Read.PreservedOf(CustomGeometryElement.SiteList).Length);
        Assert.IsTrue(run.Read.PreservedOf(CustomGeometryElement.Geometry).IsEmpty);
        Assert.AreEqual(1, run.Geometry.Handles.Count);
    }

    [TestMethod]
    public void Read_WithoutARecorder_DropsWhatItCannotHold()
    {
        Run run = Read("<a:custGeom x=\"1\"><a:avLst k=\"1\"><a:zz/></a:avLst><a:later/><a:pathLst><a:path q=\"1\"><a:weird/></a:path></a:pathLst></a:custGeom>");

        Assert.IsTrue(run.Read.Preserved.IsEmpty);
        Assert.AreEqual(0, run.Node.Preserved.Count);
        Assert.IsTrue(run.Read.PreservedOf(CustomGeometryElement.Geometry).IsEmpty);
        Assert.HasCount(1, run.Geometry.Paths);
    }

    [TestMethod]
    public void Read_ElementsOfAnotherNamespace_AreNotTheElementsOfTheSchema()
    {
        Run run = Read(
            "<a:custGeom><p:avLst xmlns:p=\"urn:other\"><p:gd name=\"a\" fmla=\"val 1\"/></p:avLst><a:pathLst><a:path><p:moveTo xmlns:p=\"urn:other\"/></a:path></a:pathLst></a:custGeom>",
            withRecorder: true);

        Assert.IsEmpty(run.Geometry.AdjustValues);
        Assert.IsEmpty(run.Geometry.Paths.Single().Commands);
        Assert.AreEqual(CustomGeometryChildren.PathList, run.Read.Children);
        Assert.HasCount(1, run.Read.PreservedOf(CustomGeometryElement.Geometry));
        Assert.HasCount(1, run.Read.PreservedOf(CustomGeometryElement.Path, 0));
        Assert.AreEqual(0, run.Count("PS0907"), "The markup-compatibility layer reports the unknown namespace itself.");
    }

    // ---- reading ----

    [TestMethod]
    public void IsCustomGeometry_OnlyMatchesCustGeomOfDrawingMl()
    {
        string xml = "<p:spPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\"><a:prstGeom prst=\"rect\"/><p:custGeom/><a:custGeom/></p:spPr>";
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);

        var matches = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                matches.Add(reader.Prefix + ":" + reader.LocalName + "=" + CustomGeometryReader.IsCustomGeometry(reader));
            }
        }

        AssertSequence(matches, "p:spPr=False", "a:prstGeom=False", "p:custGeom=False", "a:custGeom=True");
    }

    [TestMethod]
    public void Read_NullArgumentsAndAReaderThatIsNotOnAnElement_Throw()
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes("<a:custGeom xmlns:a=\"" + A + "\"/>")), PartName, ownsStream: true);

        Assert.ThrowsExactly<ArgumentNullException>(() => CustomGeometryReader.Read(null!, reader));
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomGeometryReader.Read(context, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomGeometryReader.IsCustomGeometry(null!));
        Assert.ThrowsExactly<ArgumentException>(() => CustomGeometryReader.Read(context, reader), "The reader is before the first node.");
    }

    // ---- the side table ----

    [TestMethod]
    public void Table_KeepsWhatWasReadBesideTheGeometry()
    {
        Run run = Read(FullGeometry, withRecorder: true);
        var table = new ShapeGeometryTable();
        var shape = new GroupShape();
        var other = new GroupShape();

        Assert.IsFalse(table.TryGetCustomRead(shape, out _));
        table.SetRead(shape, run.Read);

        Assert.AreEqual(run.Geometry, table.Get(shape));
        Assert.IsTrue(table.TryGetCustomRead(shape, out CustomGeometryRead read));
        Assert.AreEqual(run.Geometry, read.Geometry);
        Assert.AreEqual(run.Read.Children, read.Children);

        CustomGeometry changed = run.Geometry with { TextRect = null };
        table.Set(shape, changed);
        Assert.AreEqual(changed, table.Get(shape));
        Assert.IsTrue(table.TryGetCustomRead(shape, out read));
        Assert.AreEqual(run.Geometry, read.Geometry, "The geometry as read stays for the writer to compare with.");

        table.TransferCustomRead(shape, other);
        Assert.IsFalse(table.TryGetCustomRead(shape, out _));
        Assert.IsTrue(table.TryGetCustomRead(other, out read));
        Assert.AreEqual(run.Geometry, read.Geometry);

        Assert.IsFalse(new ShapeGeometryTable().TryGetCustomRead(other, out _), "Another table has its own reads.");
        Assert.ThrowsExactly<ArgumentNullException>(() => table.SetRead(null!, run.Read));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.TryGetCustomRead(null!, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.TransferCustomRead(shape, null!));
    }
}
