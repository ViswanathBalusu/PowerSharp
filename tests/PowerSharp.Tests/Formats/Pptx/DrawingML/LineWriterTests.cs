// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// Tests of the line writer (<see cref="LineWriter"/>, T10.02.04). The golden XML is written out by hand from the content model of <c>CT_LineProperties</c> in ECMA-376 Part 1
/// section 20.1.2.2.24 (child order, attribute order and token spelling) and the units of spec 10 section 3.2 (EMU for widths, 1/100,000 for percentages); the identity tests
/// read a fixture with <see cref="LineReader"/>, write it, read the output again and compare the records and the details, and check that a second write gives the same text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-FMT-050")]
[Requirement("SR-FMT-056")]
[Requirement("SR-FMT-111")]
public sealed class LineWriterTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Ask = "http://schemas.microsoft.com/office/drawing/2018/sketchyshapes";
    private const string SketchUri = "{C807C97D-BFC1-408E-A445-0C87EB9F89A2}";

    private const string Red = "<a:srgbClr val=\"FF0000\"/>";
    private const string Blue = "<a:srgbClr val=\"0000FF\"/>";
    private const string RedOut = "<a:srgbClr val=\"FF0000\" />";

    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
    private static readonly ColorSpec s_blue = ColorSpec.FromSrgb(0x00, 0x00, 0xFF);

    private static readonly string[] s_borderNames = ["lnL", "lnR", "lnT", "lnB", "lnTlToBr", "lnBlToTr"];
    private static readonly string[] s_lineNames = ["ln", "lnL", "lnR", "lnT", "lnB", "lnTlToBr", "lnBlToTr"];
    private static readonly char[] s_nameEnd = [' ', '/', '>'];

    // Fixtures that are already in canonical form: attributes and children in schema order, nothing left out that a reader cannot tell from an absent value. Written as the text
    // of the writer (a space before the slash of an empty element) after the normalisation of Norm, they must come back unchanged.
    private static readonly string[] s_canonical =
    [
        "<a:ln/>",
        "<a:ln w=\"0\"/>",
        "<a:ln w=\"9525\"/>",
        "<a:ln w=\"20116800\"/>",
        "<a:ln cap=\"rnd\"/>",
        "<a:ln cap=\"sq\"/>",
        "<a:ln cap=\"flat\"/>",
        "<a:ln cmpd=\"sng\"/>",
        "<a:ln cmpd=\"dbl\"/>",
        "<a:ln cmpd=\"thickThin\"/>",
        "<a:ln cmpd=\"thinThick\"/>",
        "<a:ln cmpd=\"tri\"/>",
        "<a:ln algn=\"ctr\"/>",
        "<a:ln algn=\"in\"/>",
        "<a:ln w=\"12700\" cap=\"rnd\" cmpd=\"dbl\" algn=\"in\"/>",
        "<a:ln><a:noFill/></a:ln>",
        "<a:ln><a:solidFill>" + Red + "</a:solidFill></a:ln>",
        "<a:ln><a:solidFill><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/></a:schemeClr></a:solidFill></a:ln>",
        "<a:ln><a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Blue + "</a:gs></a:gsLst><a:lin ang=\"5400000\"/></a:gradFill></a:ln>",
        "<a:ln><a:pattFill prst=\"pct5\"><a:fgClr>" + Red + "</a:fgClr><a:bgClr>" + Blue + "</a:bgClr></a:pattFill></a:ln>",
        "<a:ln><a:prstDash val=\"solid\"/></a:ln>",
        "<a:ln><a:prstDash val=\"dot\"/></a:ln>",
        "<a:ln><a:prstDash val=\"dash\"/></a:ln>",
        "<a:ln><a:prstDash val=\"lgDash\"/></a:ln>",
        "<a:ln><a:prstDash val=\"dashDot\"/></a:ln>",
        "<a:ln><a:prstDash val=\"lgDashDot\"/></a:ln>",
        "<a:ln><a:prstDash val=\"lgDashDotDot\"/></a:ln>",
        "<a:ln><a:prstDash val=\"sysDash\"/></a:ln>",
        "<a:ln><a:prstDash val=\"sysDot\"/></a:ln>",
        "<a:ln><a:prstDash val=\"sysDashDot\"/></a:ln>",
        "<a:ln><a:prstDash val=\"sysDashDotDot\"/></a:ln>",
        "<a:ln><a:prstDash/></a:ln>",
        "<a:ln><a:custDash/></a:ln>",
        "<a:ln><a:custDash><a:ds d=\"400000\" sp=\"300000\"/></a:custDash></a:ln>",
        "<a:ln><a:custDash><a:ds d=\"400000\" sp=\"300000\"/><a:ds d=\"100000\" sp=\"100000\"/></a:custDash></a:ln>",
        "<a:ln><a:custDash><a:ds d=\"0\" sp=\"200000\"/><a:ds d=\"100000\" sp=\"0\"/></a:custDash></a:ln>",
        "<a:ln><a:round/></a:ln>",
        "<a:ln><a:bevel/></a:ln>",
        "<a:ln><a:miter/></a:ln>",
        "<a:ln><a:miter lim=\"800000\"/></a:ln>",
        "<a:ln><a:miter lim=\"0\"/></a:ln>",
        "<a:ln><a:headEnd/></a:ln>",
        "<a:ln><a:headEnd type=\"none\"/></a:ln>",
        "<a:ln><a:headEnd type=\"triangle\"/></a:ln>",
        "<a:ln><a:headEnd type=\"stealth\" w=\"sm\" len=\"lg\"/></a:ln>",
        "<a:ln><a:headEnd type=\"diamond\" w=\"med\" len=\"med\"/></a:ln>",
        "<a:ln><a:headEnd type=\"oval\" w=\"lg\"/></a:ln>",
        "<a:ln><a:headEnd type=\"arrow\" len=\"sm\"/></a:ln>",
        "<a:ln><a:tailEnd/></a:ln>",
        "<a:ln><a:tailEnd type=\"triangle\" w=\"lg\" len=\"lg\"/></a:ln>",
        "<a:ln><a:headEnd w=\"sm\"/><a:tailEnd len=\"sm\"/></a:ln>",
        "<a:ln w=\"38100\" cap=\"flat\" cmpd=\"thickThin\" algn=\"ctr\"><a:solidFill>" + Red + "</a:solidFill><a:prstDash val=\"sysDash\"/><a:round/>"
            + "<a:headEnd type=\"oval\" w=\"sm\" len=\"sm\"/><a:tailEnd type=\"arrow\" w=\"lg\" len=\"lg\"/></a:ln>",
        "<a:ln><a:extLst><a:ext uri=\"{ABCD}\"><x:data xmlns:x=\"urn:test\" v=\"1\"/></a:ext><a:ext uri=\"{EF01}\"/></a:extLst></a:ln>",
        "<a:ln><a:extLst><a:ext><a:z/></a:ext></a:extLst></a:ln>",
        "<a:ln w=\"6350\"><a:noFill/><a:extLst><a:ext uri=\"" + SketchUri + "\"><ask:lineSketchStyleProps sd=\"1219033472\"><a:custGeom><a:avLst/></a:custGeom>"
            + "<ask:type><ask:lineSketchCurved/></ask:type></ask:lineSketchStyleProps></a:ext></a:extLst></a:ln>",
        "<a:lnL w=\"12700\"><a:solidFill>" + Red + "</a:solidFill></a:lnL>",
        "<a:lnR cap=\"sq\"/>",
        "<a:lnT><a:prstDash val=\"dash\"/></a:lnT>",
        "<a:lnB><a:noFill/></a:lnB>",
        "<a:lnTlToBr w=\"1\"><a:headEnd type=\"triangle\"/></a:lnTlToBr>",
        "<a:lnBlToTr><a:round/></a:lnBlToTr>",
    ];

    // Fixtures that are not canonical, with the text that the writer gives for each: children out of order, repeated or foreign elements, values outside their types.
    private static readonly (string Input, string Expected)[] s_normalized =
    [
        ("<a:ln><a:tailEnd type=\"oval\"/><a:headEnd type=\"diamond\"/><a:bevel/><a:prstDash val=\"dot\"/><a:solidFill>" + Red + "</a:solidFill></a:ln>",
            "<a:ln><a:solidFill>" + Red + "</a:solidFill><a:prstDash val=\"dot\"/><a:bevel/><a:headEnd type=\"diamond\"/><a:tailEnd type=\"oval\"/></a:ln>"),
        ("<a:ln><a:extLst><a:ext uri=\"{1}\"/></a:extLst><a:miter lim=\"100000\"/></a:ln>", "<a:ln><a:miter lim=\"100000\"/><a:extLst><a:ext uri=\"{1}\"/></a:extLst></a:ln>"),
        ("<a:ln><a:solidFill>" + Red + "</a:solidFill><a:noFill/><a:solidFill>" + Blue + "</a:solidFill></a:ln>",
            "<a:ln><a:solidFill>" + Red + "</a:solidFill><a:noFill/><a:solidFill>" + Blue + "</a:solidFill></a:ln>"),
        ("<a:ln><a:blipFill/></a:ln>", "<a:ln><a:blipFill/></a:ln>"),
        ("<a:ln><a:grpFill/><a:prstDash val=\"dot\"/></a:ln>", "<a:ln><a:grpFill/><a:prstDash val=\"dot\"/></a:ln>"),
        ("<a:ln><a:prstDash val=\"dot\"/><a:custDash><a:ds d=\"1\" sp=\"2\"/></a:custDash><a:prstDash/></a:ln>",
            "<a:ln><a:prstDash val=\"dot\"/><a:custDash><a:ds d=\"1\" sp=\"2\"/></a:custDash><a:prstDash/></a:ln>"),
        ("<a:ln><a:round/><a:bevel/><a:miter lim=\"3\"/></a:ln>", "<a:ln><a:round/><a:bevel/><a:miter lim=\"3\"/></a:ln>"),
        ("<a:ln><a:headEnd type=\"oval\"/><a:headEnd/><a:tailEnd/><a:tailEnd type=\"arrow\"/></a:ln>",
            "<a:ln><a:headEnd type=\"oval\"/><a:headEnd/><a:tailEnd/><a:tailEnd type=\"arrow\"/></a:ln>"),
        ("<a:ln><a:round><a:x/></a:round><a:headEnd type=\"oval\"><a:y/></a:headEnd><a:prstDash val=\"dot\"><a:z/></a:prstDash></a:ln>",
            "<a:ln><a:prstDash val=\"dot\"><a:z/></a:prstDash><a:round><a:x/></a:round><a:headEnd type=\"oval\"><a:y/></a:headEnd></a:ln>"),
        ("<a:ln><a:bevel><a:x/></a:bevel><a:miter lim=\"2\"><a:y/></a:miter><a:tailEnd><a:z/></a:tailEnd></a:ln>",
            "<a:ln><a:bevel><a:x/></a:bevel><a:miter lim=\"2\"><a:y/></a:miter><a:tailEnd><a:z/></a:tailEnd></a:ln>"),
        ("<a:ln><a:custDash><a:ds d=\"1\" sp=\"2\"><a:z/></a:ds><a:ds d=\"3\" sp=\"4\"/><a:q/></a:custDash></a:ln>",
            "<a:ln><a:custDash><a:ds d=\"1\" sp=\"2\"><a:z/></a:ds><a:ds d=\"3\" sp=\"4\"/><a:q/></a:custDash></a:ln>"),
        ("<a:ln><a:custDash><a:ds d=\"5\"/></a:custDash></a:ln>", "<a:ln><a:custDash><a:ds d=\"5\" sp=\"0\"/></a:custDash></a:ln>"),
        ("<a:ln><a:bogus x=\"1\"/><a:solidFill>" + Red + "</a:solidFill><a:tailEnd type=\"arrow\"/><a:extLst><a:ext uri=\"{1}\"/></a:extLst></a:ln>",
            "<a:ln><a:solidFill>" + Red + "</a:solidFill><a:tailEnd type=\"arrow\"/><a:bogus x=\"1\"/><a:extLst><a:ext uri=\"{1}\"/></a:extLst></a:ln>"),
        ("<a:ln><a:extLst><a:ext uri=\"{1}\"/></a:extLst><a:foo/><a:extLst><a:ext uri=\"{2}\"/></a:extLst></a:ln>",
            "<a:ln><a:foo/><a:extLst><a:ext uri=\"{1}\"/></a:extLst><a:extLst><a:ext uri=\"{2}\"/></a:extLst></a:ln>"),
        ("<a:ln cap=\"foo\" cmpd=\"bar\" algn=\"baz\"/>", "<a:ln cap=\"foo\" cmpd=\"bar\" algn=\"baz\"/>"),
        ("<a:ln><a:prstDash val=\"zigzag\"/><a:headEnd type=\"q\" w=\"x\" len=\"y\"/><a:tailEnd type=\"arrow\" w=\"huge\"/></a:ln>",
            "<a:ln><a:prstDash val=\"zigzag\"/><a:headEnd type=\"q\" w=\"x\" len=\"y\"/><a:tailEnd type=\"arrow\" w=\"huge\"/></a:ln>"),
        ("<a:lnL cap=\"zz\"/>", "<a:lnL cap=\"zz\"/>"),
        ("<a:ln w=\"3pt\" bogus=\"1\"/>", "<a:ln w=\"38100\"/>"),
        ("<a:ln><a:custDash><a:ds d=\"100000\" sp=\"100000\"/><a:ds d=\"0\" sp=\"0\"/></a:custDash></a:ln>",
            "<a:ln><a:custDash><a:ds d=\"100000\" sp=\"100000\"/><a:ds d=\"0\" sp=\"0\"/></a:custDash></a:ln>"),
    ];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // Reads the first element of the line type of <p:root ...>INNER</p:root>.
    private static LineReadResult ReadLine(string inner, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        string xml = "<p:root xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:ask=\"" + Ask + "\">" + inner + "</p:root>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName.StartsWith("ln", StringComparison.Ordinal))
            {
                return LineReader.Read(context, reader);
            }
        }

        Assert.Fail("The fixture has no line.");
        return default;
    }

    private static LineReadResult ReadLine(string inner)
    {
        LineReadResult result = ReadLine(inner, out _);
        return result;
    }

    // Writes <p:root ...>BODY</p:root> and returns what is inside the root. The root declares p, a and ask.
    private static string Write(Action<PptxXmlWriter> body, OoxmlConformance conformance = OoxmlConformance.Transitional, RecordingDiagnosticsSink? sink = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart, conformance))
        {
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.Use("ask", Ask);
            writer.StartRoot("root", namespaces);
            body(writer);
            writer.EndElement();
            writer.Complete();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray());
        int start = text.IndexOf("<p:root", StringComparison.Ordinal);
        int open = text.IndexOf('>', start);
        if (text[open - 1] == '/')
        {
            return string.Empty;
        }

        int close = text.LastIndexOf("</p:root>", StringComparison.Ordinal);
        return text.Substring(open + 1, close - open - 1);
    }

    private static string WriteLine(
        LineProperties? line,
        LineReadDetails? details = null,
        string elementName = "ln",
        OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        return Write(writer => LineWriter.Write(writer, line, details, elementName: elementName), conformance);
    }

    private static string WriteRead(LineReadResult result, string elementName = "ln")
    {
        return WriteLine(result.Line, result.Details, elementName);
    }

    // The text of the writer without the space before the slash of an empty element, and without the declarations of the prefixes of the root that the raw XML of a preserved
    // element repeats on itself (they are valid and redundant), to compare with fixtures that are written by hand.
    private static string Norm(string xml)
    {
        return xml
            .Replace(" xmlns:a=\"" + A + "\"", string.Empty, StringComparison.Ordinal)
            .Replace(" xmlns:ask=\"" + Ask + "\"", string.Empty, StringComparison.Ordinal)
            .Replace(" />", "/>", StringComparison.Ordinal);
    }

    private static string NameOf(string fixture)
    {
        int end = fixture.IndexOfAny(s_nameEnd, 1);
        return fixture[3..end];
    }

    private static DashStop Stop(int dash, int space)
    {
        return new DashStop(new Ratio(dash), new Ratio(space));
    }

    // The details of the first read and of the read of the output: the output has the children in schema order, so the lists that follow document order are compared as sets.
    private static void AssertSameDetails(LineReadDetails expected, LineReadDetails actual)
    {
        CollectionAssert.AreEqual(
            expected.UnknownTokens.Select(static t => t.Key + "=" + t.Token).Order(StringComparer.Ordinal).ToArray(),
            actual.UnknownTokens.Select(static t => t.Key + "=" + t.Token).Order(StringComparer.Ordinal).ToArray());
        CollectionAssert.AreEqual(expected.DeclaredAttributes.Order(StringComparer.Ordinal).ToArray(), actual.DeclaredAttributes.Order(StringComparer.Ordinal).ToArray());
        CollectionAssert.AreEqual(expected.DashStopOriginals.ToArray(), actual.DashStopOriginals.ToArray());
        Assert.AreEqual(expected.HasEmptyCustomDash, actual.HasEmptyCustomDash);
        CollectionAssert.AreEqual(expected.Extensions.Select(static e => e.Uri).ToArray(), actual.Extensions.Select(static e => e.Uri).ToArray());
        CollectionAssert.AreEqual(
            expected.PreservedElements.Select(static e => e.Parent).Order(StringComparer.Ordinal).ToArray(),
            actual.PreservedElements.Select(static e => e.Parent).Order(StringComparer.Ordinal).ToArray());
        Assert.AreEqual(expected.Fill.IsEmpty, actual.Fill.IsEmpty);
    }
    // ---- element and container ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Null_WritesNothing_AndReturnsFalse()
    {
        bool written = true;
        string xml = Write(writer => written = LineWriter.Write(writer, null));
        Assert.IsFalse(written);
        Assert.AreEqual(string.Empty, xml);
    }

    [TestMethod]
    public void EmptyLine_IsWrittenAsAnEmptyElement()
    {
        bool written = false;
        string xml = Write(writer => written = LineWriter.Write(writer, new LineProperties()));
        Assert.IsTrue(written);
        Assert.AreEqual("<a:ln />", xml);
    }

    [TestMethod]
    [DataRow("ln")]
    [DataRow("lnL")]
    [DataRow("lnR")]
    [DataRow("lnT")]
    [DataRow("lnB")]
    [DataRow("lnTlToBr")]
    [DataRow("lnBlToTr")]
    public void ElementName_EveryElementOfTheLineTypeIsWritten(string name)
    {
        var line = new LineProperties(width: new Length(12_700), fill: Fill.None);
        Assert.AreEqual("<a:" + name + " w=\"12700\"><a:noFill /></a:" + name + ">", WriteLine(line, elementName: name));
        Assert.IsTrue(LineWriter.IsLineElementName(name));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("LN")]
    [DataRow("lnX")]
    [DataRow("effectLst")]
    public void ElementName_ThatIsNotOfTheLineType_Throws(string name)
    {
        Assert.IsFalse(LineWriter.IsLineElementName(name));
        _ = Assert.Throws<ArgumentException>(() => WriteLine(new LineProperties(), elementName: name));
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        _ = Assert.Throws<ArgumentNullException>(() => LineWriter.IsLineElementName(null!));
        _ = Assert.Throws<ArgumentNullException>(() => LineWriter.RegisterNamespaces(null!, new LineProperties()));
        _ = Assert.Throws<ArgumentNullException>(() => Write(writer => LineWriter.Write(writer, new LineProperties(), prefix: null!)));
        _ = Assert.Throws<ArgumentNullException>(() => Write(writer => LineWriter.Write(writer, new LineProperties(), elementName: null!)));
        _ = Assert.Throws<ArgumentNullException>(() => LineWriter.Write(null!, new LineProperties()));
    }

    [TestMethod]
    public void Container_TheLineGoesAfterTheFillOfTheShapeProperties()
    {
        // p:spPr: xfrm and geometry, then the fill, then a:ln (ECMA-376 Part 1, CT_ShapeProperties).
        string xml = Write(writer =>
        {
            writer.StartElement("p", "spPr");
            writer.StartElement("a", "prstGeom");
            writer.WriteAttribute("prst", "rect");
            writer.EndElement();
            _ = LineWriter.Write(writer, LineProperties.Solid(s_red, new Length(9_525)));
            writer.EndElement();
        });
        Assert.AreEqual("<p:spPr><a:prstGeom prst=\"rect\" /><a:ln w=\"9525\"><a:solidFill>" + RedOut + "</a:solidFill></a:ln></p:spPr>", xml);
    }

    [TestMethod]
    public void Container_CellBordersAreWrittenInTheirSchemaOrder()
    {
        // a:tcPr: lnL, lnR, lnT, lnB, lnTlToBr, lnBlToTr (CT_TableCellProperties).
        string xml = Write(writer =>
        {
            writer.StartElement("a", "tcPr");
            foreach (string name in s_borderNames)
            {
                _ = LineWriter.Write(writer, new LineProperties(width: new Length(1)), elementName: name);
            }

            writer.EndElement();
        });
        Assert.AreEqual(
            "<a:tcPr><a:lnL w=\"1\" /><a:lnR w=\"1\" /><a:lnT w=\"1\" /><a:lnB w=\"1\" /><a:lnTlToBr w=\"1\" /><a:lnBlToTr w=\"1\" /></a:tcPr>",
            xml);
    }

    [TestMethod]
    public void Prefix_IsTheOneTheCallerGives()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            writer.StartRoot("root", new NamespaceOrder("d", A));
            _ = LineWriter.Write(writer, new LineProperties(width: new Length(5), join: LineJoin.Round, fill: Fill.Solid(s_red)), prefix: "d");
            writer.EndElement();
            writer.Complete();
        }

        StringAssert.Contains(Encoding.UTF8.GetString(stream.ToArray()), "<d:ln w=\"5\"><d:solidFill><d:srgbClr val=\"FF0000\" /></d:solidFill><d:round /></d:ln>");
    }

    [TestMethod]
    public void RegisterNamespaces_UsesTheDrawingNamespaceForALine_AndNothingForANull()
    {
        var empty = new NamespaceOrder("p", P);
        LineWriter.RegisterNamespaces(empty, null);
        Assert.IsFalse(empty.Contains("a"));
        var used = new NamespaceOrder("p", P);
        LineWriter.RegisterNamespaces(used, LineProperties.Solid(s_red, new Length(1)), LineReadDetails.Empty);
        Assert.IsTrue(used.Contains("a"));
    }

    // ---- 5.8.1 attributes ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(0L, "0")]
    [DataRow(1L, "1")]
    [DataRow(9_525L, "9525")]
    [DataRow(20_116_800L, "20116800")]
    public void Width_IsWrittenInEmu(long emu, string expected)
    {
        Assert.AreEqual("<a:ln w=\"" + expected + "\" />", WriteLine(new LineProperties(width: new Length(emu))));
    }

    [TestMethod]
    [DataRow(LineCap.Round, "rnd")]
    [DataRow(LineCap.Square, "sq")]
    [DataRow(LineCap.Flat, "flat")]
    public void Cap_IsWrittenAsItsToken_EvenAtTheSchemaDefault(LineCap cap, string token)
    {
        Assert.AreEqual("<a:ln cap=\"" + token + "\" />", WriteLine(new LineProperties(cap: cap)));
        Assert.AreEqual(token, LineWriter.GetCapToken(cap));
    }

    [TestMethod]
    [DataRow(CompoundLine.Single, "sng")]
    [DataRow(CompoundLine.Double, "dbl")]
    [DataRow(CompoundLine.ThickThin, "thickThin")]
    [DataRow(CompoundLine.ThinThick, "thinThick")]
    [DataRow(CompoundLine.Triple, "tri")]
    public void Compound_IsWrittenAsItsToken_EvenAtTheSchemaDefault(CompoundLine compound, string token)
    {
        Assert.AreEqual("<a:ln cmpd=\"" + token + "\" />", WriteLine(new LineProperties(compound: compound)));
        Assert.AreEqual(token, LineWriter.GetCompoundToken(compound));
    }

    [TestMethod]
    [DataRow(PenAlignment.Center, "ctr")]
    [DataRow(PenAlignment.Inset, "in")]
    public void Alignment_IsWrittenAsItsToken_EvenAtTheSchemaDefault(PenAlignment alignment, string token)
    {
        Assert.AreEqual("<a:ln algn=\"" + token + "\" />", WriteLine(new LineProperties(alignment: alignment)));
        Assert.AreEqual(token, LineWriter.GetAlignmentToken(alignment));
    }

    [TestMethod]
    public void Attributes_AreWrittenInTheOrderOfTheComplexType()
    {
        var line = new LineProperties(width: new Length(38_100), cap: LineCap.Square, compound: CompoundLine.Triple, alignment: PenAlignment.Inset);
        Assert.AreEqual("<a:ln w=\"38100\" cap=\"sq\" cmpd=\"tri\" algn=\"in\" />", WriteLine(line));
    }

    // ---- 5.8.2 fill ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Fill_EachKindOfTheChoiceIsWrittenFirstInsideTheLine()
    {
        Assert.AreEqual("<a:ln><a:noFill /></a:ln>", WriteLine(new LineProperties(fill: Fill.None)));
        Assert.AreEqual("<a:ln><a:solidFill>" + RedOut + "</a:solidFill></a:ln>", WriteLine(new LineProperties(fill: Fill.Solid(s_red))));
        Assert.AreEqual(
            "<a:ln><a:gradFill><a:gsLst><a:gs pos=\"0\">" + RedOut + "</a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"0000FF\" /></a:gs></a:gsLst><a:lin ang=\"5400000\" /></a:gradFill></a:ln>",
            WriteLine(new LineProperties(fill: Fill.LinearGradient(new Angle(5_400_000), new GradientStop(Ratio.Zero, s_red), new GradientStop(Ratio.One, s_blue)))));
        Assert.AreEqual(
            "<a:ln><a:pattFill prst=\"pct5\"><a:fgClr>" + RedOut + "</a:fgClr></a:pattFill></a:ln>",
            WriteLine(new LineProperties(fill: new PatternFill(PresetPattern.Percent5, s_red, null))));
    }

    [TestMethod]
    public void Fill_TheDetailsOfTheFillGoBackThroughTheFillWriter()
    {
        LineReadResult result = ReadLine("<a:ln><a:gradFill flip=\"diagonal\"><a:lin ang=\"0\"/></a:gradFill></a:ln>");
        Assert.AreEqual("<a:ln><a:gradFill flip=\"diagonal\"><a:lin ang=\"0\" /></a:gradFill></a:ln>", WriteRead(result));
    }

    // ---- 5.8.3 dash ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(PresetLineDash.Solid, "solid")]
    [DataRow(PresetLineDash.Dot, "dot")]
    [DataRow(PresetLineDash.Dash, "dash")]
    [DataRow(PresetLineDash.LargeDash, "lgDash")]
    [DataRow(PresetLineDash.DashDot, "dashDot")]
    [DataRow(PresetLineDash.LargeDashDot, "lgDashDot")]
    [DataRow(PresetLineDash.LargeDashDotDot, "lgDashDotDot")]
    [DataRow(PresetLineDash.SystemDash, "sysDash")]
    [DataRow(PresetLineDash.SystemDot, "sysDot")]
    [DataRow(PresetLineDash.SystemDashDot, "sysDashDot")]
    [DataRow(PresetLineDash.SystemDashDotDot, "sysDashDotDot")]
    public void PresetDash_IsWrittenAsItsToken_ForALineThatWasNotRead(PresetLineDash preset, string token)
    {
        Assert.AreEqual("<a:ln><a:prstDash val=\"" + token + "\" /></a:ln>", WriteLine(new LineProperties(dash: LineDash.Preset(preset))));
        Assert.AreEqual(token, LineWriter.GetPresetDashToken(preset));
    }

    [TestMethod]
    public void PresetDash_Unknown_HasNoTokenOfItsOwn()
    {
        Assert.IsNull(LineWriter.GetPresetDashToken(PresetLineDash.Unknown));
        Assert.AreEqual("<a:ln><a:prstDash /></a:ln>", WriteLine(new LineProperties(dash: LineDash.Preset(PresetLineDash.Unknown))));
    }

    [TestMethod]
    public void PresetDash_SolidWithoutVal_StaysWithoutVal_AndADeclaredSolidKeepsIt()
    {
        LineReadResult without = ReadLine("<a:ln><a:prstDash/></a:ln>");
        Assert.AreEqual("<a:ln><a:prstDash /></a:ln>", WriteRead(without));
        LineReadResult declared = ReadLine("<a:ln><a:prstDash val=\"solid\"/></a:ln>");
        Assert.AreEqual("<a:ln><a:prstDash val=\"solid\" /></a:ln>", WriteRead(declared));
    }

    [TestMethod]
    public void PresetDash_AChangedValue_IsWrittenWhateverTheFileDeclared()
    {
        LineReadResult without = ReadLine("<a:ln><a:prstDash/></a:ln>");
        Assert.AreEqual("<a:ln><a:prstDash val=\"dot\" /></a:ln>", WriteLine(without.Line with { Dash = LineDash.Preset(PresetLineDash.Dot) }, without.Details));
    }

    [TestMethod]
    public void PresetDash_ATokenOutsideTheType_GoesBackWhileTheRecordIsUnknown()
    {
        LineReadResult result = ReadLine("<a:ln><a:prstDash val=\"zigzag\"/></a:ln>", out RecordingDiagnosticsSink sink);
        sink.AssertCodes("PS1002");
        Assert.AreEqual("<a:ln><a:prstDash val=\"zigzag\" /></a:ln>", WriteRead(result));
        Assert.AreEqual("<a:ln><a:prstDash val=\"dash\" /></a:ln>", WriteLine(result.Line with { Dash = LineDash.Preset(PresetLineDash.Dash) }, result.Details));
    }

    [TestMethod]
    public void CustomDash_WritesEachStopWithBothRatios()
    {
        var line = new LineProperties(dash: LineDash.Custom([Stop(400_000, 300_000), Stop(100_000, 100_000)]));
        Assert.AreEqual("<a:ln><a:custDash><a:ds d=\"400000\" sp=\"300000\" /><a:ds d=\"100000\" sp=\"100000\" /></a:custDash></a:ln>", WriteLine(line));
    }

    [TestMethod]
    public void CustomDash_RatiosAreWrittenAsPercentStringsInStrict()
    {
        var line = new LineProperties(dash: LineDash.Custom([Stop(400_000, 50_000)]));
        Assert.AreEqual("<a:ln><a:custDash><a:ds d=\"400%\" sp=\"50%\" /></a:custDash></a:ln>", WriteLine(line, conformance: OoxmlConformance.Strict));
    }

    [TestMethod]
    public void CustomDash_AStopThatWasRaisedFromZero_GoesBackAsZeroWhileItHoldsTheRaisedRatio()
    {
        LineReadResult result = ReadLine("<a:ln><a:custDash><a:ds d=\"0\" sp=\"200000\"/><a:ds d=\"100000\"/></a:custDash></a:ln>", out RecordingDiagnosticsSink sink);
        sink.AssertCodes("PS1007", "PS1007");
        Assert.AreEqual(LineReader.MinimumDashRatio, ((CustomDash)result.Line.Dash!).Stops[0].Dash);
        Assert.AreEqual("<a:ln><a:custDash><a:ds d=\"0\" sp=\"200000\" /><a:ds d=\"100000\" sp=\"0\" /></a:custDash></a:ln>", WriteRead(result));
    }

    [TestMethod]
    public void CustomDash_ARaisedStopThatTheModelChanged_IsWrittenWithTheNewRatio()
    {
        LineReadResult result = ReadLine("<a:ln><a:custDash><a:ds d=\"0\" sp=\"200000\"/><a:ds d=\"0\" sp=\"0\"/></a:custDash></a:ln>", out _);
        LineProperties changed = result.Line with { Dash = LineDash.Custom([Stop(5_000, 200_000), Stop(70_000, 1)]) };
        Assert.AreEqual("<a:ln><a:custDash><a:ds d=\"5000\" sp=\"200000\" /><a:ds d=\"70000\" sp=\"0\" /></a:custDash></a:ln>", WriteLine(changed, result.Details));
    }

    [TestMethod]
    public void CustomDash_Empty_GoesBackEmptyWhileTheLineHoldsTheSolidDash()
    {
        LineReadResult result = ReadLine("<a:ln><a:custDash/></a:ln>");
        Assert.IsTrue(result.Details.HasEmptyCustomDash);
        Assert.AreEqual("<a:ln><a:custDash /></a:ln>", WriteRead(result));
        Assert.AreEqual("<a:ln><a:prstDash val=\"dot\" /></a:ln>", WriteLine(result.Line with { Dash = LineDash.Preset(PresetLineDash.Dot) }, result.Details));
        Assert.AreEqual("<a:ln />", WriteLine(result.Line with { Dash = null }, result.Details));
        Assert.AreEqual(
            "<a:ln><a:custDash><a:ds d=\"1\" sp=\"1\" /></a:custDash></a:ln>",
            WriteLine(result.Line with { Dash = LineDash.Custom([Stop(1, 1)]) }, result.Details));
    }

    // ---- 5.8.4 join ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Join_EachKindIsWrittenAsItsElement()
    {
        Assert.AreEqual("<a:ln><a:round /></a:ln>", WriteLine(new LineProperties(join: LineJoin.Round)));
        Assert.AreEqual("<a:ln><a:bevel /></a:ln>", WriteLine(new LineProperties(join: LineJoin.Bevel)));
        Assert.AreEqual("<a:ln><a:miter /></a:ln>", WriteLine(new LineProperties(join: LineJoin.Miter())));
        Assert.AreEqual("<a:ln><a:miter lim=\"800000\" /></a:ln>", WriteLine(new LineProperties(join: LineJoin.Miter(new Ratio(800_000)))));
        Assert.AreEqual("<a:ln><a:miter lim=\"0\" /></a:ln>", WriteLine(new LineProperties(join: LineJoin.Miter(Ratio.Zero))));
    }

    [TestMethod]
    public void Join_MiterLimitIsAPercentStringInStrict()
    {
        Assert.AreEqual("<a:ln><a:miter lim=\"800%\" /></a:ln>", WriteLine(new LineProperties(join: LineJoin.Miter(new Ratio(800_000))), conformance: OoxmlConformance.Strict));
    }

    // ---- 5.8.5 ends ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(LineEndType.None, "none")]
    [DataRow(LineEndType.Triangle, "triangle")]
    [DataRow(LineEndType.Stealth, "stealth")]
    [DataRow(LineEndType.Diamond, "diamond")]
    [DataRow(LineEndType.Oval, "oval")]
    [DataRow(LineEndType.Arrow, "arrow")]
    public void End_TypeIsWrittenAsItsToken_ForALineThatWasNotRead(LineEndType type, string token)
    {
        Assert.AreEqual("<a:ln><a:headEnd type=\"" + token + "\" /><a:tailEnd type=\"" + token + "\" /></a:ln>", WriteLine(new LineProperties(head: new LineEnd(type), tail: new LineEnd(type))));
        Assert.AreEqual(token, LineWriter.GetEndTypeToken(type));
    }

    [TestMethod]
    [DataRow(LineEndSize.Small, "sm")]
    [DataRow(LineEndSize.Medium, "med")]
    [DataRow(LineEndSize.Large, "lg")]
    public void End_WidthAndLengthAreWrittenAsTheirTokens_EvenAtTheSchemaDefault(LineEndSize size, string token)
    {
        Assert.AreEqual("<a:ln><a:headEnd type=\"oval\" w=\"" + token + "\" len=\"" + token + "\" /></a:ln>", WriteLine(new LineProperties(head: new LineEnd(LineEndType.Oval, size, size))));
        Assert.AreEqual(token, LineWriter.GetEndSizeToken(size));
    }

    [TestMethod]
    public void End_WidthAndLengthAreIndependent_AndAbsentOnesStayOut()
    {
        Assert.AreEqual("<a:ln><a:headEnd type=\"arrow\" w=\"lg\" /></a:ln>", WriteLine(new LineProperties(head: new LineEnd(LineEndType.Arrow, LineEndSize.Large))));
        Assert.AreEqual("<a:ln><a:tailEnd type=\"arrow\" len=\"sm\" /></a:ln>", WriteLine(new LineProperties(tail: new LineEnd(LineEndType.Arrow, null, LineEndSize.Small))));
    }

    [TestMethod]
    public void End_TypeNoneWithoutTheAttribute_StaysWithoutIt_AndADeclaredOneKeepsIt()
    {
        LineReadResult without = ReadLine("<a:ln><a:headEnd w=\"sm\"/><a:tailEnd/></a:ln>");
        Assert.AreEqual("<a:ln><a:headEnd w=\"sm\" /><a:tailEnd /></a:ln>", WriteRead(without));
        LineReadResult declared = ReadLine("<a:ln><a:headEnd type=\"none\"/><a:tailEnd type=\"none\"/></a:ln>");
        Assert.AreEqual("<a:ln><a:headEnd type=\"none\" /><a:tailEnd type=\"none\" /></a:ln>", WriteRead(declared));
    }

    [TestMethod]
    public void End_ATypeThatTheModelChanged_IsWrittenWhateverTheFileDeclared()
    {
        LineReadResult without = ReadLine("<a:ln><a:headEnd/></a:ln>");
        Assert.AreEqual("<a:ln><a:headEnd type=\"stealth\" /></a:ln>", WriteLine(without.Line with { Head = new LineEnd(LineEndType.Stealth) }, without.Details));
    }

    [TestMethod]
    public void End_TokensOutsideTheirTypes_GoBackWhileTheRecordHoldsWhatTheyReadAs()
    {
        LineReadResult result = ReadLine("<a:ln><a:headEnd type=\"q\" w=\"x\" len=\"y\"/></a:ln>", out RecordingDiagnosticsSink sink);
        sink.AssertCodes("PS1002", "PS1002", "PS1002");
        Assert.AreEqual("<a:ln><a:headEnd type=\"q\" w=\"x\" len=\"y\" /></a:ln>", WriteRead(result));
        LineProperties changed = result.Line with { Head = new LineEnd(LineEndType.Oval, LineEndSize.Large, LineEndSize.Small) };
        Assert.AreEqual("<a:ln><a:headEnd type=\"oval\" w=\"lg\" len=\"sm\" /></a:ln>", WriteLine(changed, result.Details));
    }

    [TestMethod]
    public void Attributes_TokensOutsideTheirTypes_GoBackWhileTheLineDeclaresNothing_AndGiveWayToADeclaredValue()
    {
        LineReadResult result = ReadLine("<a:ln cap=\"foo\" cmpd=\"bar\" algn=\"baz\"/>", out RecordingDiagnosticsSink sink);
        sink.AssertCodes("PS1002", "PS1002", "PS1002");
        Assert.AreEqual("<a:ln cap=\"foo\" cmpd=\"bar\" algn=\"baz\" />", WriteRead(result));
        LineProperties changed = result.Line with { Cap = LineCap.Flat, Compound = CompoundLine.Double, Alignment = PenAlignment.Inset };
        Assert.AreEqual("<a:ln cap=\"flat\" cmpd=\"dbl\" algn=\"in\" />", WriteLine(changed, result.Details));
    }

    [TestMethod]
    public void Attributes_TheKeyOfAnUnknownTokenFollowsTheNameOfTheElement()
    {
        LineReadResult result = ReadLine("<a:lnT cap=\"zz\"/>", out _);
        Assert.AreEqual("<a:lnT cap=\"zz\" />", WriteLine(result.Line, result.Details, "lnT"));
        Assert.AreEqual("<a:lnB />", WriteLine(result.Line, result.Details, "lnB"));
    }

    // ---- 5.8 order ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Order_AFullLineIsWrittenInSchemaOrder()
    {
        var line = new LineProperties(
            width: new Length(38_100),
            cap: LineCap.Round,
            compound: CompoundLine.Double,
            alignment: PenAlignment.Inset,
            fill: Fill.Solid(s_red),
            dash: LineDash.Preset(PresetLineDash.Dash),
            join: LineJoin.Miter(new Ratio(800_000)),
            head: new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Small),
            tail: new LineEnd(LineEndType.Arrow, LineEndSize.Medium));
        Assert.AreEqual(
            "<a:ln w=\"38100\" cap=\"rnd\" cmpd=\"dbl\" algn=\"in\"><a:solidFill>" + RedOut + "</a:solidFill><a:prstDash val=\"dash\" /><a:miter lim=\"800000\" />"
            + "<a:headEnd type=\"triangle\" w=\"lg\" len=\"sm\" /><a:tailEnd type=\"arrow\" w=\"med\" /></a:ln>",
            WriteLine(line));
    }

    [TestMethod]
    public void Order_ChildrenInTheFileAreWrittenInSchemaOrder()
    {
        LineReadResult result = ReadLine("<a:ln><a:extLst><a:ext uri=\"{1}\"/></a:extLst><a:tailEnd type=\"oval\"/><a:headEnd type=\"diamond\"/><a:bevel/><a:prstDash val=\"dot\"/><a:noFill/></a:ln>");
        Assert.AreEqual(
            "<a:ln><a:noFill/><a:prstDash val=\"dot\"/><a:bevel/><a:headEnd type=\"diamond\"/><a:tailEnd type=\"oval\"/><a:extLst><a:ext uri=\"{1}\"/></a:extLst></a:ln>",
            Norm(WriteRead(result)));
    }

    // ---- 5.8.6 preserved elements -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Preserved_ARepeatedFill_GoesBehindTheFill_WhileTheLineHasOne()
    {
        LineReadResult result = ReadLine("<a:ln><a:solidFill>" + Red + "</a:solidFill><a:noFill/><a:solidFill>" + Blue + "</a:solidFill></a:ln>");
        Assert.AreEqual(2, result.Details.PreservedElements.Length);
        Assert.AreEqual("<a:ln><a:solidFill>" + Red + "</a:solidFill><a:noFill/><a:solidFill>" + Blue + "</a:solidFill></a:ln>", Norm(WriteRead(result)));
        Assert.AreEqual("<a:ln />", WriteLine(result.Line with { Fill = null }, result.Details));
    }

    [TestMethod]
    public void Preserved_APictureFill_IsKeptWhileNoFillIsDeclared_AndGoesBehindOneThatIs()
    {
        LineReadResult result = ReadLine("<a:ln><a:blipFill/><a:prstDash val=\"dot\"/></a:ln>", out RecordingDiagnosticsSink sink);
        sink.AssertCodes("PS0410");
        Assert.IsNull(result.Line.Fill);
        Assert.AreEqual("<a:ln><a:blipFill/><a:prstDash val=\"dot\"/></a:ln>", Norm(WriteRead(result)));
        Assert.AreEqual(
            "<a:ln><a:solidFill>" + Red + "</a:solidFill><a:blipFill/><a:prstDash val=\"dot\"/></a:ln>",
            Norm(WriteLine(result.Line with { Fill = Fill.Solid(s_red) }, result.Details)));
    }

    [TestMethod]
    public void Preserved_ARepeatedDash_GoesBehindTheDash_OnlyWhileTheLineHasADash()
    {
        LineReadResult result = ReadLine("<a:ln><a:prstDash val=\"dot\"/><a:custDash><a:ds d=\"1\" sp=\"2\"/></a:custDash><a:prstDash/></a:ln>");
        Assert.AreEqual("<a:ln><a:prstDash val=\"dot\"/><a:custDash><a:ds d=\"1\" sp=\"2\"/></a:custDash><a:prstDash/></a:ln>", Norm(WriteRead(result)));
        Assert.AreEqual("<a:ln />", WriteLine(result.Line with { Dash = null }, result.Details));
    }

    [TestMethod]
    public void Preserved_ARepeatedJoinAndRepeatedEnds_GoBehindTheirSlots()
    {
        LineReadResult result = ReadLine("<a:ln><a:round/><a:bevel/><a:miter lim=\"3\"/><a:headEnd type=\"oval\"/><a:headEnd/><a:tailEnd/><a:tailEnd type=\"arrow\"/></a:ln>");
        Assert.AreEqual(
            "<a:ln><a:round/><a:bevel/><a:miter lim=\"3\"/><a:headEnd type=\"oval\"/><a:headEnd/><a:tailEnd/><a:tailEnd type=\"arrow\"/></a:ln>",
            Norm(WriteRead(result)));
        Assert.AreEqual("<a:ln><a:headEnd type=\"oval\"/><a:headEnd/></a:ln>", Norm(WriteLine(result.Line with { Join = null, Tail = null }, result.Details)));
    }

    [TestMethod]
    public void Preserved_ContentOfTheElementsThatHaveNone_GoesBackAtTheirEnd()
    {
        LineReadResult result = ReadLine(
            "<a:ln><a:custDash><a:ds d=\"1\" sp=\"2\"><a:z/></a:ds><a:ds d=\"3\" sp=\"4\"/><a:q/></a:custDash><a:miter lim=\"2\"><a:y/></a:miter>"
            + "<a:tailEnd><a:w/></a:tailEnd></a:ln>");
        Assert.AreEqual(
            "<a:ln><a:custDash><a:ds d=\"1\" sp=\"2\"><a:z/></a:ds><a:ds d=\"3\" sp=\"4\"/><a:q/></a:custDash><a:miter lim=\"2\"><a:y/></a:miter><a:tailEnd><a:w/></a:tailEnd></a:ln>",
            Norm(WriteRead(result)));
    }

    [TestMethod]
    public void Preserved_ContentOfAStopTheLineNoLongerHas_IsLeftOut()
    {
        LineReadResult result = ReadLine("<a:ln><a:custDash><a:ds d=\"1\" sp=\"2\"/><a:ds d=\"3\" sp=\"4\"><a:z/></a:ds></a:custDash></a:ln>");
        LineProperties shorter = result.Line with { Dash = LineDash.Custom([Stop(1, 2)]) };
        Assert.AreEqual("<a:ln><a:custDash><a:ds d=\"1\" sp=\"2\" /></a:custDash></a:ln>", WriteLine(shorter, result.Details));
    }

    [TestMethod]
    public void Preserved_ForeignChildren_GoBehindTheEndsAndBeforeTheExtensionList()
    {
        LineReadResult result = ReadLine("<a:ln><a:bogus x=\"1\"/><a:extLst><a:ext uri=\"{1}\"/></a:extLst><a:solidFill>" + Red + "</a:solidFill><a:tailEnd type=\"arrow\"/></a:ln>");
        Assert.AreEqual(
            "<a:ln><a:solidFill>" + Red + "</a:solidFill><a:tailEnd type=\"arrow\"/><a:bogus x=\"1\"/><a:extLst><a:ext uri=\"{1}\"/></a:extLst></a:ln>",
            Norm(WriteRead(result)));
    }

    [TestMethod]
    public void Preserved_ASecondExtensionList_GoesBehindTheFirst()
    {
        LineReadResult result = ReadLine("<a:ln><a:extLst><a:ext uri=\"{1}\"/></a:extLst><a:foo/><a:extLst><a:ext uri=\"{2}\"/></a:extLst></a:ln>");
        Assert.AreEqual(
            "<a:ln><a:foo/><a:extLst><a:ext uri=\"{1}\"/></a:extLst><a:extLst><a:ext uri=\"{2}\"/></a:extLst></a:ln>",
            Norm(WriteRead(result)));
    }

    [TestMethod]
    public void Preserved_ASecondExtensionList_StaysWhenTheFirstWasEmptyOrAbsent()
    {
        LineReadResult result = ReadLine("<a:ln><a:extLst/><a:extLst><a:ext uri=\"{2}\"/></a:extLst></a:ln>");
        Assert.AreEqual("<a:ln><a:extLst><a:ext uri=\"{2}\"/></a:extLst></a:ln>", Norm(WriteRead(result)));
    }

    // ---- extensions ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Extensions_AreWrittenAsTheFileHadThemInFileOrderInOneList()
    {
        LineReadResult result = ReadLine("<a:ln><a:extLst><a:ext uri=\"{B}\"><x:d xmlns:x=\"urn:t\" v=\"1\"/></a:ext><a:ext uri=\"{A}\"/><a:ext/></a:extLst></a:ln>");
        Assert.AreEqual(3, result.Details.Extensions.Length);
        Assert.AreEqual("<a:ln><a:extLst><a:ext uri=\"{B}\"><x:d xmlns:x=\"urn:t\" v=\"1\"/></a:ext><a:ext uri=\"{A}\"/><a:ext/></a:extLst></a:ln>", Norm(WriteRead(result)));
    }

    [TestMethod]
    public void Extensions_NoneAndNoDetails_WriteNoList()
    {
        Assert.AreEqual("<a:ln w=\"1\" />", WriteLine(new LineProperties(width: new Length(1)), LineReadDetails.Empty));
    }

    [TestMethod]
    public void Extensions_TheSketchStyleOfTheFile_IsWrittenAsTheFileHadItWhileTheSketchIsUnchanged()
    {
        // The sketch is mapped to line.Sketch; while it is unchanged the extension goes back as the raw XML of the file, which the root of the part declares.
        string sketch = "<a:ext uri=\"" + SketchUri + "\"><ask:lineSketchStyleProps sd=\"7\"><a:custGeom><a:avLst/></a:custGeom><ask:type><ask:lineSketchScribble/></ask:type></ask:lineSketchStyleProps></a:ext>";
        LineReadResult result = ReadLine("<a:ln w=\"6350\"><a:noFill/><a:extLst>" + sketch + "</a:extLst></a:ln>");
        Assert.AreEqual(new LineSketch(LineSketchType.Scribble, 7), result.Line!.Sketch);
        Assert.AreEqual("<a:ln w=\"6350\"><a:noFill/><a:extLst>" + sketch + "</a:extLst></a:ln>", Norm(WriteRead(result)));
    }

    [TestMethod]
    public void Extensions_AChangedSketch_IsWrittenInTheOfficeFormAtThePlaceOfTheFile_KeepingUriAndGeometry()
    {
        string other = "<a:ext uri=\"{ABCD}\"><x:data xmlns:x=\"urn:test\"/></a:ext>";
        string geometry = "<a:prstGeom prst=\"roundRect\"><a:avLst/></a:prstGeom>";
        LineReadResult result = ReadLine(
            "<a:ln><a:extLst><a:ext uri=\"{FEDC}\"><ask:lineSketchStyleProps sd=\"7\">" + geometry + "<ask:type><ask:lineSketchScribble/></ask:type></ask:lineSketchStyleProps></a:ext>" + other + "</a:extLst></a:ln>");

        LineProperties changed = result.Line!.With(sketch: new LineSketch(LineSketchType.Curved, 99));
        string written = Norm(WriteLine(changed, result.Details));

        Assert.AreEqual(
            "<a:ln><a:extLst><a:ext uri=\"{FEDC}\"><ask:lineSketchStyleProps sd=\"99\">" + geometry + "<ask:type><ask:lineSketchCurved/></ask:type></ask:lineSketchStyleProps></a:ext>" + other + "</a:extLst></a:ln>",
            written);
    }

    [TestMethod]
    public void Extensions_ALineWithoutSketchAnyMore_LeavesTheSketchStyleOut_AndTheOtherExtensionsStay()
    {
        string other = "<a:ext uri=\"{ABCD}\"><x:data xmlns:x=\"urn:test\"/></a:ext>";
        LineReadResult result = ReadLine(
            "<a:ln><a:extLst><a:ext uri=\"" + SketchUri + "\"><ask:lineSketchStyleProps sd=\"7\"><ask:type><ask:lineSketchCurved/></ask:type></ask:lineSketchStyleProps></a:ext>" + other + "</a:extLst></a:ln>");
        var withoutSketch = new LineProperties(result.Line!.Width, result.Line.Cap, result.Line.Compound, result.Line.Alignment, result.Line.Fill, result.Line.Dash, result.Line.Join, result.Line.Head, result.Line.Tail);

        Assert.AreEqual("<a:ln><a:extLst>" + other + "</a:extLst></a:ln>", Norm(WriteLine(withoutSketch, result.Details)));
        Assert.AreEqual("<a:ln/>", Norm(WriteLine(withoutSketch, ReadLine("<a:ln><a:extLst><a:ext uri=\"" + SketchUri + "\"><ask:lineSketchStyleProps><ask:type><ask:lineSketchCurved/></ask:type></ask:lineSketchStyleProps></a:ext></a:extLst></a:ln>").Details)));
    }

    [TestMethod]
    public void Extensions_ANewSketch_IsWrittenInTheOfficeFormBehindTheExtensionsOfTheFile()
    {
        string other = "<a:ext uri=\"{ABCD}\"><x:data xmlns:x=\"urn:test\"/></a:ext>";
        LineReadResult result = ReadLine("<a:ln><a:extLst>" + other + "</a:extLst></a:ln>");
        LineProperties sketched = result.Line!.With(sketch: new LineSketch(LineSketchType.Freehand, 5));

        Assert.AreEqual(
            "<a:ln><a:extLst>" + other + "<a:ext uri=\"" + SketchUri + "\"><ask:lineSketchStyleProps sd=\"5\"><ask:type><ask:lineSketchFreehand/></ask:type></ask:lineSketchStyleProps></a:ext></a:extLst></a:ln>",
            Norm(WriteLine(sketched, result.Details)));
        Assert.AreEqual(
            "<a:ln><a:extLst><a:ext uri=\"" + SketchUri + "\"><ask:lineSketchStyleProps><ask:type><ask:lineSketchCurved/></ask:type></ask:lineSketchStyleProps></a:ext></a:extLst></a:ln>",
            Norm(WriteLine(new LineProperties(sketch: new LineSketch(LineSketchType.Curved)))));
    }

    [TestMethod]
    public void Extensions_ASecondSketchStyleOfTheFile_IsWrittenAsTheFileHadIt()
    {
        string first = "<a:ext uri=\"" + SketchUri + "\"><ask:lineSketchStyleProps sd=\"1\"><ask:type><ask:lineSketchCurved/></ask:type></ask:lineSketchStyleProps></a:ext>";
        string second = "<a:ext uri=\"{FEDC}\"><ask:lineSketchStyleProps sd=\"2\"><ask:type><ask:lineSketchScribble/></ask:type></ask:lineSketchStyleProps></a:ext>";
        LineReadResult result = ReadLine("<a:ln><a:extLst>" + first + second + "</a:extLst></a:ln>");

        Assert.AreEqual(new LineSketch(LineSketchType.Curved, 1), result.Line!.Sketch);
        Assert.AreEqual("<a:ln><a:extLst>" + first + second + "</a:extLst></a:ln>", Norm(WriteRead(result)));
    }

    [TestMethod]
    [DataRow(LineSketchType.None)]
    [DataRow(LineSketchType.Curved)]
    [DataRow(LineSketchType.Freehand)]
    [DataRow(LineSketchType.Scribble)]
    public void Extensions_ReadWriteRead_KeepsEachSketchType_AndAChangedSeed(LineSketchType type)
    {
        string name = "lineSketch" + type;
        LineReadResult first = ReadLine(
            "<a:ln w=\"6350\"><a:noFill/><a:extLst><a:ext uri=\"" + SketchUri + "\"><ask:lineSketchStyleProps sd=\"1219033472\"><a:custGeom><a:avLst/></a:custGeom><ask:type><ask:" + name + "/></ask:type></ask:lineSketchStyleProps></a:ext></a:extLst></a:ln>");
        Assert.AreEqual(new LineSketch(type, 1219033472u), first.Line!.Sketch);

        LineReadResult again = ReadLine(WriteRead(first));
        Assert.AreEqual(first.Line.Sketch, again.Line!.Sketch);
        Assert.AreEqual(first.Line, again.Line);

        var reseeded = new LineSketch(type, 42u);
        LineReadResult third = ReadLine(WriteLine(first.Line.With(sketch: reseeded), first.Details));
        Assert.AreEqual(reseeded, third.Line!.Sketch);
        Assert.AreEqual(1, third.Details.Extensions.Length);
        StringAssert.Contains(third.Details.Extensions[0].RawXml, "custGeom", StringComparison.Ordinal);
    }

    [TestMethod]
    public void RegisterNamespaces_PutsAskOnTheRoot_OnlyWhenASketchIsInvolved()
    {
        var none = new NamespaceOrder("p", P);
        LineWriter.RegisterNamespaces(none, new LineProperties(sketch: null), LineReadDetails.Empty);
        Assert.IsFalse(none.Contains("ask"));

        var sketched = new NamespaceOrder("p", P);
        LineWriter.RegisterNamespaces(sketched, new LineProperties(sketch: new LineSketch(LineSketchType.Curved)), LineReadDetails.Empty);
        Assert.IsTrue(sketched.Contains("ask"));

        LineReadResult read = ReadLine("<a:ln><a:extLst><a:ext uri=\"" + SketchUri + "\"><ask:lineSketchStyleProps><ask:type><ask:lineSketchNone/></ask:type></ask:lineSketchStyleProps></a:ext></a:extLst></a:ln>");
        var fromFile = new NamespaceOrder("p", P);
        LineWriter.RegisterNamespaces(fromFile, new LineProperties(), read.Details);
        Assert.IsTrue(fromFile.Contains("ask"));
    }

    // ---- identity -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Identity_CanonicalFixtures_AreWrittenBackUnchanged()
    {
        foreach (string fixture in s_canonical)
        {
            LineReadResult result = ReadLine(fixture, out RecordingDiagnosticsSink sink);
            string written = WriteRead(result, NameOf(fixture));
            Assert.AreEqual(fixture, Norm(written), "Fixture " + fixture);
            _ = sink;
        }
    }

    [TestMethod]
    public void Identity_NormalizedFixtures_AreWrittenAsTheirExpectedText()
    {
        foreach ((string input, string expected) in s_normalized)
        {
            LineReadResult result = ReadLine(input, out _);
            Assert.AreEqual(expected, Norm(WriteRead(result, NameOf(input))), "Fixture " + input);
        }
    }

    [TestMethod]
    public void Identity_ReadWriteRead_GivesTheSameRecordsAndDetails_AndASecondWriteTheSameText()
    {
        foreach (string fixture in s_canonical.Concat(s_normalized.Select(static pair => pair.Input)))
        {
            string name = NameOf(fixture);
            LineReadResult first = ReadLine(fixture, out _);
            string written = WriteRead(first, name);
            LineReadResult second = ReadLine(written, out _);
            Assert.AreEqual(first.Line, second.Line, "Fixture " + fixture);
            AssertSameDetails(first.Details, second.Details);
            Assert.AreEqual(written, WriteRead(second, name), "Fixture " + fixture);
        }
    }

    [TestMethod]
    public void Identity_EveryElementOfTheLineType_RoundTripsItsAttributesAndChildren()
    {
        foreach (string name in s_lineNames)
        {
            string fixture = "<a:" + name + " w=\"9525\" cap=\"flat\"><a:solidFill>" + Red + "</a:solidFill><a:prstDash val=\"sysDot\"/><a:round/><a:tailEnd type=\"triangle\"/></a:" + name + ">";
            LineReadResult result = ReadLine(fixture);
            Assert.AreEqual(fixture, Norm(WriteRead(result, name)));
        }
    }

    [TestMethod]
    public void Identity_AModelThatWasNotRead_ReadsBackEqual()
    {
        var line = new LineProperties(
            width: new Length(19_050),
            cap: LineCap.Flat,
            compound: CompoundLine.ThinThick,
            alignment: PenAlignment.Center,
            fill: Fill.Solid(s_blue),
            dash: LineDash.Custom([Stop(300_000, 100_000), Stop(50_000, 150_000)]),
            join: LineJoin.Miter(new Ratio(250_000)),
            head: new LineEnd(LineEndType.Stealth, LineEndSize.Small, LineEndSize.Large),
            tail: new LineEnd(LineEndType.None));
        LineReadResult back = ReadLine(WriteLine(line), out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.AreEqual(line, back.Line);
    }

    [TestMethod]
    public void Identity_NewLinesOfEveryPresetAndEnd_ReadBackEqual()
    {
        foreach (PresetLineDash preset in Enum.GetValues<PresetLineDash>().Where(static p => p != PresetLineDash.Unknown))
        {
            foreach (LineEndType type in Enum.GetValues<LineEndType>())
            {
                var line = new LineProperties(dash: LineDash.Preset(preset), head: new LineEnd(type), tail: new LineEnd(type, LineEndSize.Large));
                Assert.AreEqual(line, ReadLine(WriteLine(line)).Line);
            }
        }
    }

    [TestMethod]
    public void Write_ReportsNothing()
    {
        var sink = new RecordingDiagnosticsSink();
        var line = new LineProperties(width: new Length(9_525), fill: Fill.Solid(s_red), dash: LineDash.Custom([Stop(100_000, 100_000)]), join: LineJoin.Round);
        _ = Write(writer => LineWriter.Write(writer, line), sink: sink);
        sink.AssertNone();
    }
}
