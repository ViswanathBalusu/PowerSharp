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
/// Tests of the line reader (<see cref="LineReader"/>, T10.02.03) over hand-written fixtures of spec 10 section 5.8. The expected values are worked out from the attribute
/// definitions of ECMA-376 Part 1 section 20.1.2.2.24 (<c>a:ln</c>) and the units of spec 10 section 3.2 (EMU for widths, 1/100,000 for percentages), not taken from the code
/// under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-FMT-050")]
[Requirement("SR-FMT-051")]
[Requirement("SR-FMT-052")]
[Requirement("SR-FMT-053")]
[Requirement("SR-FMT-054")]
[Requirement("SR-FMT-111")]
public sealed class LineReaderTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PStrict = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string RStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string C = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string Ask = "http://schemas.microsoft.com/office/drawing/2018/sketchyshapes";
    private const string SketchUri = "{C807C97D-BFC1-408E-A445-0C87EB9F89A2}";

    private const string Red = "<a:srgbClr val=\"FF0000\"/>";

    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // A part <p:root ...>INNER</p:root> whose root declares the namespaces of the fixtures.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;
        private readonly PptxReadContext _context;

        public Harness(string inner, ConformanceClass conformance = ConformanceClass.Transitional, ResourceLimits? limits = null)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            _context = new PptxReadContext(_scope, conformance: conformance);
            bool strict = conformance == ConformanceClass.Strict;
            string xml = "<p:root xmlns:p=\"" + (strict ? PStrict : P) + "\" xmlns:a=\"" + (strict ? AStrict : A) + "\" xmlns:r=\"" + (strict ? RStrict : R)
                + "\" xmlns:c=\"" + C + "\" xmlns:ask=\"" + Ask + "\">" + inner + "</p:root>";
            Reader = _context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxPartReader Reader { get; }

        // Moves to the first element that is a line (a:ln or one of its relatives such as a:lnL) and reads it.
        public LineReadResult ReadLine()
        {
            MoveTo(static reader => reader.NodeType == XmlNodeType.Element && reader.LocalName.StartsWith("ln", StringComparison.Ordinal));
            return LineReader.Read(_context, Reader);
        }

        // Reads with the context of the harness the element that the test has moved to.
        public LineReadResult ReadHere()
        {
            return LineReader.Read(_context, Reader);
        }

        public PptxReadContext Context => _context;

        public void MoveTo(Func<PptxPartReader, bool> predicate)
        {
            while (Reader.Read())
            {
                if (predicate(Reader))
                {
                    return;
                }
            }

            Assert.Fail("The fixture has no element to read.");
        }

        public string Position()
        {
            return Reader.NodeType + ":" + Reader.LocalName;
        }

        public string NextElement()
        {
            while (Reader.Read())
            {
                if (Reader.NodeType == XmlNodeType.Element)
                {
                    return Reader.LocalName;
                }
            }

            return "(end)";
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    private static LineProperties ReadLine(string xml)
    {
        using var h = new Harness(xml);
        LineReadResult result = h.ReadLine();
        h.Sink.AssertNone();
        return result.Line;
    }

    private static LineProperties ReadLine(string xml, out LineReadDetails details, out RecordingDiagnosticsSink sink)
    {
        using var h = new Harness(xml);
        LineReadResult result = h.ReadLine();
        details = result.Details;
        sink = h.Sink;
        return result.Line;
    }

    private static string Ln(string attributes, string children = "")
    {
        return "<a:ln " + attributes + ">" + children + "</a:ln>";
    }

    // ---- 5.8.1 attributes -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void EmptyLine_DeclaresNothing()
    {
        using var h = new Harness("<p:spPr><a:ln/><a:effectLst/></p:spPr>");
        LineReadResult result = h.ReadLine();
        h.Sink.AssertNone();
        Assert.AreEqual(new LineProperties(), result.Line);
        Assert.IsTrue(result.Details.IsEmpty);
        Assert.AreSame(LineReadDetails.Empty, result.Details);
    }

    [TestMethod]
    [DataRow("0", 0L)]
    [DataRow("1", 1L)]
    [DataRow("9525", 9_525L)]
    [DataRow("38100", 38_100L)]
    [DataRow("20116800", 20_116_800L)]
    public void Width_MapsEmuWithinTheRangeOfTheType(string text, long expected)
    {
        LineProperties line = ReadLine("<a:ln w=\"" + text + "\"/>");
        Assert.AreEqual(new Length(expected), line.Width);
    }

    [TestMethod]
    public void Width_AsAUniversalMeasure_IsConvertedToEmu()
    {
        // 3pt is 3 x 12,700 EMU (spec 10 section 3.2).
        using var h = new Harness("<a:ln w=\"3pt\"/>");
        LineProperties line = h.ReadLine().Line;
        Assert.AreEqual(new Length(38_100), line.Width);
    }

    [TestMethod]
    public void Width_Absent_StaysNull()
    {
        Assert.IsNull(ReadLine("<a:ln cap=\"rnd\"/>").Width);
    }

    [TestMethod]
    [DataRow("20116801", 20_116_800L)]
    [DataRow("99999999", 20_116_800L)]
    [DataRow("-1", 0L)]
    public void Width_OutsideTheRange_IsClampedWithPs0411(string text, long expected)
    {
        LineProperties line = ReadLine("<a:ln w=\"" + text + "\"/>", out _, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new Length(expected), line.Width);
        sink.AssertCodes("PS0411");
    }

    [TestMethod]
    public void Width_ThatIsNotANumber_StaysNullWithPs0410()
    {
        LineProperties line = ReadLine("<a:ln w=\"wide\"/>", out _, out RecordingDiagnosticsSink sink);
        Assert.IsNull(line.Width);
        sink.AssertCodes("PS0410");
    }

    [TestMethod]
    [DataRow("rnd", LineCap.Round)]
    [DataRow("sq", LineCap.Square)]
    [DataRow("flat", LineCap.Flat)]
    public void Cap_MapsItsThreeTokens(string token, LineCap expected)
    {
        Assert.AreEqual(expected, ReadLine("<a:ln cap=\"" + token + "\"/>").Cap);
    }

    [TestMethod]
    [DataRow("sng", CompoundLine.Single)]
    [DataRow("dbl", CompoundLine.Double)]
    [DataRow("thickThin", CompoundLine.ThickThin)]
    [DataRow("thinThick", CompoundLine.ThinThick)]
    [DataRow("tri", CompoundLine.Triple)]
    public void Compound_MapsItsFiveTokens(string token, CompoundLine expected)
    {
        Assert.AreEqual(expected, ReadLine("<a:ln cmpd=\"" + token + "\"/>").Compound);
    }

    [TestMethod]
    [DataRow("ctr", PenAlignment.Center)]
    [DataRow("in", PenAlignment.Inset)]
    public void Alignment_MapsItsTwoTokens(string token, PenAlignment expected)
    {
        Assert.AreEqual(expected, ReadLine("<a:ln algn=\"" + token + "\"/>").Alignment);
    }

    [TestMethod]
    public void Enumerations_Absent_StayNull()
    {
        LineProperties line = ReadLine("<a:ln w=\"1\"/>");
        Assert.IsNull(line.Cap);
        Assert.IsNull(line.Compound);
        Assert.IsNull(line.Alignment);
    }

    [TestMethod]
    [DataRow("cap", "round", "ln@cap")]
    [DataRow("cmpd", "double", "ln@cmpd")]
    [DataRow("algn", "inside", "ln@algn")]
    [DataRow("cap", "", "ln@cap")]
    public void Enumerations_OutsideTheirType_ReadAsNullWithPs1002AndTheTokenKept(string attribute, string token, string key)
    {
        LineProperties line = ReadLine("<a:ln " + attribute + "=\"" + token + "\"/>", out LineReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.IsNull(line.Cap);
        Assert.IsNull(line.Compound);
        Assert.IsNull(line.Alignment);
        sink.AssertCodes("PS1002");
        Assert.AreEqual(token, details.GetUnknownToken(key));
        Assert.IsFalse(details.IsEmpty);
    }

    [TestMethod]
    public void AllAttributes_TogetherMapToTheirMembers()
    {
        LineProperties line = ReadLine("<a:ln w=\"25400\" cap=\"sq\" cmpd=\"thinThick\" algn=\"in\"/>");
        Assert.AreEqual(new LineProperties(new Length(25_400), LineCap.Square, CompoundLine.ThinThick, PenAlignment.Inset), line);
    }

    // ---- 5.8.2 the fill choice ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Fill_NoFill_IsTheSharedNoFill()
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:noFill/>"));
        Assert.AreSame(Fill.None, line.Fill);
    }

    [TestMethod]
    public void Fill_Solid_ReadsItsColor()
    {
        LineProperties line = ReadLine(Ln("w=\"12700\"", "<a:solidFill>" + Red + "</a:solidFill>"));
        Assert.AreEqual(new SolidFill(s_red), line.Fill);
        Assert.AreEqual(new Length(12_700), line.Width);
    }

    [TestMethod]
    public void Fill_Gradient_ReadsStopsAndShading()
    {
        LineProperties line = ReadLine(Ln(
            string.Empty,
            "<a:gradFill rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\"/></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"0000FF\"/></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill>"));
        var gradient = (GradientFill)line.Fill!;
        Assert.AreEqual(2, gradient.Stops.Count);
        Assert.AreEqual(Ratio.One, gradient.Stops[1].Position);
        Assert.AreEqual(new LinearShading(new Angle(5_400_000), false), gradient.Shading);
        Assert.AreEqual(true, gradient.RotateWithShape);
    }

    [TestMethod]
    public void Fill_Pattern_ReadsPresetAndColors()
    {
        LineProperties line = ReadLine(Ln(
            string.Empty,
            "<a:pattFill prst=\"pct50\"><a:fgClr><a:srgbClr val=\"FF0000\"/></a:fgClr><a:bgClr><a:srgbClr val=\"FFFFFF\"/></a:bgClr></a:pattFill>"));
        var pattern = (PatternFill)line.Fill!;
        Assert.AreEqual(PresetPattern.Percent50, pattern.Pattern);
        Assert.AreEqual(s_red, pattern.Foreground);
        Assert.AreEqual(ColorSpec.FromSrgb(0xFF, 0xFF, 0xFF), pattern.Background);
    }

    [TestMethod]
    public void Fill_Details_AreKeptForTheWriter()
    {
        ReadLine(
            Ln(string.Empty, "<a:gradFill flip=\"xy\"><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\"/></a:gs></a:gsLst><a:lin ang=\"0\"/></a:gradFill>"),
            out LineReadDetails details,
            out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.IsTrue(details.Fill.IsDeclared("gradFill@flip"));
        Assert.IsTrue(details.Fill.IsDeclared("lin@ang"));
    }

    [TestMethod]
    public void Fill_SolidWithoutAColor_DeclaresNothingWithPs0410()
    {
        LineProperties line = ReadLine(Ln("w=\"1\"", "<a:solidFill/>"), out _, out RecordingDiagnosticsSink sink);
        Assert.IsNull(line.Fill);
        sink.AssertCodes("PS0410");
    }

    [TestMethod]
    [DataRow("<a:blipFill><a:blip/></a:blipFill>", "blipFill")]
    [DataRow("<a:grpFill/>", "grpFill")]
    public void Fill_ThatALineDoesNotAllow_IsPreservedWithPs0410(string element, string localName)
    {
        LineProperties line = ReadLine(Ln("w=\"1\"", element), out LineReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.IsNull(line.Fill);
        sink.AssertCodes("PS0410");
        FillPreservedElement preserved = details.PreservedElements.Single();
        Assert.AreEqual("after:fill", preserved.Parent);
        Assert.Contains("<a:" + localName, preserved.Xml);
    }

    [TestMethod]
    public void Fill_ARejectedElementDoesNotTakeTheSlotOfALaterFill()
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:grpFill/><a:solidFill>" + Red + "</a:solidFill>"), out LineReadDetails details, out _);
        Assert.AreEqual(new SolidFill(s_red), line.Fill);
        Assert.AreEqual(1, details.PreservedElements.Length);
    }

    [TestMethod]
    public void Fill_ASecondFill_IsPreservedAfterTheFirst()
    {
        LineProperties line = ReadLine(
            Ln(string.Empty, "<a:noFill/><a:solidFill>" + Red + "</a:solidFill>"),
            out LineReadDetails details,
            out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.AreSame(Fill.None, line.Fill);
        FillPreservedElement preserved = details.PreservedElements.Single();
        Assert.AreEqual("after:fill", preserved.Parent);
        Assert.Contains("<a:solidFill", preserved.Xml);
    }

    // ---- 5.8.3 dashes ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("solid", PresetLineDash.Solid)]
    [DataRow("dot", PresetLineDash.Dot)]
    [DataRow("dash", PresetLineDash.Dash)]
    [DataRow("lgDash", PresetLineDash.LargeDash)]
    [DataRow("dashDot", PresetLineDash.DashDot)]
    [DataRow("lgDashDot", PresetLineDash.LargeDashDot)]
    [DataRow("lgDashDotDot", PresetLineDash.LargeDashDotDot)]
    [DataRow("sysDash", PresetLineDash.SystemDash)]
    [DataRow("sysDot", PresetLineDash.SystemDot)]
    [DataRow("sysDashDot", PresetLineDash.SystemDashDot)]
    [DataRow("sysDashDotDot", PresetLineDash.SystemDashDotDot)]
    public void PresetDash_MapsEachOfTheElevenTokens(string token, PresetLineDash expected)
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:prstDash val=\"" + token + "\"/>"), out LineReadDetails details, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.AreEqual(new PresetDash(expected), line.Dash);
        Assert.IsTrue(details.IsDeclared("prstDash@val"));
    }

    [TestMethod]
    public void PresetDash_UnknownToken_IsUnknownWithPs1002AndTheTokenKept()
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:prstDash val=\"wavy\"/>"), out LineReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new PresetDash(PresetLineDash.Unknown), line.Dash);
        sink.AssertCodes("PS1002");
        Assert.AreEqual("wavy", details.GetUnknownToken("prstDash@val"));
        Assert.IsTrue(details.IsDeclared("prstDash@val"));
    }

    [TestMethod]
    public void PresetDash_WithoutVal_IsSolidAndNotDeclared()
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:prstDash/>"), out LineReadDetails details, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.AreEqual(new PresetDash(PresetLineDash.Solid), line.Dash);
        Assert.IsFalse(details.IsDeclared("prstDash@val"));
    }

    [TestMethod]
    public void CustomDash_MapsEveryStopInOrder()
    {
        // d and sp are ratios of the line width: 400000 is 4 widths, 300000 is 3 widths.
        LineProperties line = ReadLine(Ln(string.Empty, "<a:custDash><a:ds d=\"400000\" sp=\"300000\"/><a:ds d=\"100000\" sp=\"250000\"/></a:custDash>"));
        var dash = (CustomDash)line.Dash!;
        Assert.AreEqual(2, dash.Stops.Count);
        Assert.AreEqual(new DashStop(new Ratio(400_000), new Ratio(300_000)), dash.Stops[0]);
        Assert.AreEqual(new DashStop(new Ratio(100_000), new Ratio(250_000)), dash.Stops[1]);
    }

    [TestMethod]
    public void CustomDash_AcceptsPercentSigns()
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:custDash><a:ds d=\"400%\" sp=\"300%\"/></a:custDash>"), out _, out _);
        Assert.AreEqual(new DashStop(new Ratio(400_000), new Ratio(300_000)), ((CustomDash)line.Dash!).Stops[0]);
    }

    [TestMethod]
    public void CustomDash_KeepsMoreStopsThanTheRenderingLimit()
    {
        // MaxCustomDashStops (256) limits rendering only; the extra stops are kept (spec 10 section 8).
        string stops = string.Concat(Enumerable.Repeat("<a:ds d=\"100000\" sp=\"100000\"/>", 300));
        LineProperties line = ReadLine(Ln(string.Empty, "<a:custDash>" + stops + "</a:custDash>"));
        Assert.AreEqual(300, ((CustomDash)line.Dash!).Stops.Count);
    }

    [TestMethod]
    [DataRow("<a:ds d=\"0\" sp=\"300000\"/>", 0, 300_000)]
    [DataRow("<a:ds d=\"100000\" sp=\"0\"/>", 100_000, 0)]
    [DataRow("<a:ds d=\"100000\"/>", 100_000, 0)]
    [DataRow("<a:ds sp=\"100000\"/>", 0, 100_000)]
    public void CustomDash_AZeroRatio_IsRaisedToOneUnitWithPs1007AndTheDeclaredPairKept(string stop, int declaredDash, int declaredSpace)
    {
        LineProperties line = ReadLine(
            Ln(string.Empty, "<a:custDash><a:ds d=\"200000\" sp=\"200000\"/>" + stop + "</a:custDash>"),
            out LineReadDetails details,
            out RecordingDiagnosticsSink sink);
        var dash = (CustomDash)line.Dash!;
        DashStop raised = dash.Stops[1];
        Assert.AreEqual(declaredDash == 0 ? 1 : declaredDash, raised.Dash.Units);
        Assert.AreEqual(declaredSpace == 0 ? 1 : declaredSpace, raised.Space.Units);
        Assert.AreEqual(new DashStop(new Ratio(200_000), new Ratio(200_000)), dash.Stops[0]);
        sink.AssertCodes("PS1007");
        Assert.AreEqual(new DashStopOriginal(1, declaredDash, declaredSpace), details.DashStopOriginals.Single());
    }

    [TestMethod]
    public void CustomDash_WithoutStops_IsSolidAndRemembered()
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:custDash/>"), out LineReadDetails details, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.AreEqual(LineDash.Solid, line.Dash);
        Assert.IsTrue(details.HasEmptyCustomDash);
    }

    [TestMethod]
    public void CustomDash_ForeignChildren_ArePreservedUnderTheirParent()
    {
        ReadLine(
            Ln(string.Empty, "<a:custDash><a:ds d=\"100000\" sp=\"100000\"><a:x/></a:ds><a:y/></a:custDash>"),
            out LineReadDetails details,
            out _);
        Assert.AreEqual(2, details.PreservedElements.Length);
        Assert.AreEqual("ds[0]", details.PreservedElements[0].Parent);
        Assert.Contains("<a:x", details.PreservedElements[0].Xml);
        Assert.AreEqual("custDash", details.PreservedElements[1].Parent);
    }

    [TestMethod]
    public void Dash_ASecondDashElement_IsPreservedAfterTheFirst()
    {
        LineProperties line = ReadLine(
            Ln(string.Empty, "<a:prstDash val=\"dot\"/><a:custDash><a:ds d=\"100000\" sp=\"100000\"/></a:custDash>"),
            out LineReadDetails details,
            out _);
        Assert.AreEqual(new PresetDash(PresetLineDash.Dot), line.Dash);
        Assert.AreEqual("after:dash", details.PreservedElements.Single().Parent);
    }

    // ---- 5.8.4 joins ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Join_Round_IsTheSharedRoundJoin()
    {
        Assert.AreSame(LineJoin.Round, ReadLine(Ln(string.Empty, "<a:round/>")).Join);
    }

    [TestMethod]
    public void Join_Bevel_IsTheSharedBevelJoin()
    {
        Assert.AreSame(LineJoin.Bevel, ReadLine(Ln(string.Empty, "<a:bevel/>")).Join);
    }

    [TestMethod]
    [DataRow("<a:miter/>", null)]
    [DataRow("<a:miter lim=\"800000\"/>", 800_000)]
    [DataRow("<a:miter lim=\"0\"/>", 0)]
    [DataRow("<a:miter lim=\"150%\"/>", 150_000)]
    public void Join_Miter_MapsItsOptionalLimit(string xml, int? expectedUnits)
    {
        LineProperties line = ReadLine(Ln(string.Empty, xml), out _, out _);
        var miter = (MiterJoin)line.Join!;
        Assert.AreEqual(expectedUnits is { } units ? new Ratio(units) : (Ratio?)null, miter.Limit);
    }

    [TestMethod]
    public void Join_NegativeMiterLimit_IsClampedToZeroWithPs0411()
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:miter lim=\"-5\"/>"), out _, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new Ratio(0), ((MiterJoin)line.Join!).Limit);
        sink.AssertCodes("PS0411");
    }

    [TestMethod]
    public void Join_ASecondJoin_IsPreservedAfterTheFirst()
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:bevel/><a:round/>"), out LineReadDetails details, out _);
        Assert.AreSame(LineJoin.Bevel, line.Join);
        FillPreservedElement preserved = details.PreservedElements.Single();
        Assert.AreEqual("after:join", preserved.Parent);
        Assert.Contains("<a:round", preserved.Xml);
    }

    [TestMethod]
    public void Join_ContentOfAJoinElement_IsPreservedUnderItsName()
    {
        ReadLine(Ln(string.Empty, "<a:miter lim=\"1\"><a:x/></a:miter>"), out LineReadDetails details, out _);
        Assert.AreEqual("miter", details.PreservedElements.Single().Parent);
    }

    // ---- 5.8.5 ends ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("none", LineEndType.None)]
    [DataRow("triangle", LineEndType.Triangle)]
    [DataRow("stealth", LineEndType.Stealth)]
    [DataRow("diamond", LineEndType.Diamond)]
    [DataRow("oval", LineEndType.Oval)]
    [DataRow("arrow", LineEndType.Arrow)]
    public void Ends_MapTheSixTypes(string token, LineEndType expected)
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:headEnd type=\"" + token + "\"/><a:tailEnd type=\"" + token + "\"/>"));
        Assert.AreEqual(new LineEnd(expected), line.Head);
        Assert.AreEqual(new LineEnd(expected), line.Tail);
    }

    [TestMethod]
    [DataRow("sm", LineEndSize.Small)]
    [DataRow("med", LineEndSize.Medium)]
    [DataRow("lg", LineEndSize.Large)]
    public void Ends_MapWidthAndLength(string token, LineEndSize expected)
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:headEnd type=\"arrow\" w=\"" + token + "\"/><a:tailEnd type=\"arrow\" len=\"" + token + "\"/>"));
        Assert.AreEqual(new LineEnd(LineEndType.Arrow, expected, null), line.Head);
        Assert.AreEqual(new LineEnd(LineEndType.Arrow, null, expected), line.Tail);
    }

    [TestMethod]
    public void Ends_HeadAndTailAreSeparate()
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:tailEnd type=\"oval\" w=\"lg\" len=\"sm\"/>"));
        Assert.IsNull(line.Head);
        Assert.AreEqual(new LineEnd(LineEndType.Oval, LineEndSize.Large, LineEndSize.Small), line.Tail);
    }

    [TestMethod]
    public void Ends_WithoutAType_AreNoneAndTheTypeIsNotDeclared()
    {
        LineProperties line = ReadLine(Ln(string.Empty, "<a:headEnd/><a:tailEnd type=\"none\"/>"), out LineReadDetails details, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.AreEqual(new LineEnd(LineEndType.None), line.Head);
        Assert.AreEqual(new LineEnd(LineEndType.None), line.Tail);
        Assert.IsFalse(details.IsDeclared("headEnd@type"));
        Assert.IsTrue(details.IsDeclared("tailEnd@type"));
    }

    [TestMethod]
    public void Ends_TokensOutsideTheirTypes_ReadAsTheDefaultWithPs1002AndTheTokenKept()
    {
        LineProperties line = ReadLine(
            Ln(string.Empty, "<a:headEnd type=\"circle\" w=\"huge\" len=\"tiny\"/>"),
            out LineReadDetails details,
            out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new LineEnd(LineEndType.None), line.Head);
        sink.AssertCodes("PS1002", "PS1002", "PS1002");
        Assert.AreEqual("circle", details.GetUnknownToken("headEnd@type"));
        Assert.AreEqual("huge", details.GetUnknownToken("headEnd@w"));
        Assert.AreEqual("tiny", details.GetUnknownToken("headEnd@len"));
        Assert.IsTrue(details.IsDeclared("headEnd@type"));
    }

    [TestMethod]
    public void Ends_ARepeatedEnd_IsPreservedAfterTheFirst()
    {
        LineProperties line = ReadLine(
            Ln(string.Empty, "<a:headEnd type=\"oval\"/><a:headEnd type=\"arrow\"/><a:tailEnd/><a:tailEnd type=\"arrow\"/>"),
            out LineReadDetails details,
            out _);
        Assert.AreEqual(LineEndType.Oval, line.Head!.Type);
        Assert.AreEqual(2, details.PreservedElements.Length);
        Assert.AreEqual("after:headEnd", details.PreservedElements[0].Parent);
        Assert.AreEqual("after:tailEnd", details.PreservedElements[1].Parent);
    }

    // ---- 5.8.6 extensions and preserved content -------------------------------------------------------------------------------------------

    [TestMethod]
    public void Extensions_AreKeptAsRawXmlInFileOrder()
    {
        string sketch = "<a:ext uri=\"" + SketchUri + "\"><ask:lineSketchStyleProps sd=\"1219033472\"><a:custGeom/><ask:type><ask:lineSketchCurved/></ask:type></ask:lineSketchStyleProps></a:ext>";
        string other = "<a:ext uri=\"{ABCD}\"><x:data xmlns:x=\"urn:test\"/></a:ext>";
        LineProperties line = ReadLine(Ln("w=\"1\"", "<a:solidFill>" + Red + "</a:solidFill><a:extLst>" + sketch + other + "</a:extLst>"), out LineReadDetails details, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.AreEqual(new Length(1), line.Width);
        Assert.AreEqual(2, details.Extensions.Length);
        Assert.AreEqual(SketchUri, details.Extensions[0].Uri);
        Assert.Contains("ask:lineSketchStyleProps", details.Extensions[0].RawXml);
        Assert.Contains("sd=\"1219033472\"", details.Extensions[0].RawXml);
        Assert.Contains("lineSketchCurved", details.Extensions[0].RawXml);
        Assert.AreEqual("{ABCD}", details.Extensions[1].Uri);
        Assert.Contains("urn:test", details.Extensions[1].RawXml);
        Assert.IsTrue(details.PreservedElements.IsEmpty);
    }

    [TestMethod]
    public void Extensions_AnExtensionWithoutAUri_IsKeptWithANullUri()
    {
        ReadLine(Ln(string.Empty, "<a:extLst><a:ext><a:z/></a:ext></a:extLst>"), out LineReadDetails details, out _);
        Assert.IsNull(details.Extensions.Single().Uri);
    }

    [TestMethod]
    public void Extensions_EmptyList_KeepsNothing()
    {
        ReadLine(Ln(string.Empty, "<a:extLst/>"), out LineReadDetails details, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.IsTrue(details.Extensions.IsEmpty);
    }

    [TestMethod]
    public void Extensions_BeyondTheLimit_AreDropped()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxExtensionsPerList = 2 };
        string list = "<a:extLst><a:ext uri=\"{1}\"/><a:ext uri=\"{2}\"/><a:ext uri=\"{3}\"/></a:extLst>";
        using var h = new Harness(Ln(string.Empty, list), limits: limits);
        LineReadResult result = h.ReadLine();
        Assert.AreEqual(2, result.Details.Extensions.Length);
        Assert.AreEqual("{2}", result.Details.Extensions[1].Uri);
    }

    [TestMethod]
    public void Extensions_ASecondList_IsPreservedUnderTheLine()
    {
        ReadLine(Ln(string.Empty, "<a:extLst><a:ext uri=\"{1}\"/></a:extLst><a:extLst><a:ext uri=\"{2}\"/></a:extLst>"), out LineReadDetails details, out _);
        Assert.AreEqual(1, details.Extensions.Length);
        FillPreservedElement preserved = details.PreservedElements.Single();
        Assert.AreEqual("ln", preserved.Parent);
        Assert.Contains("{2}", preserved.Xml);
    }

    [TestMethod]
    public void UnknownChildren_ArePreservedUnderTheLine()
    {
        ReadLine(Ln(string.Empty, "<a:noFill/><a:mystery x=\"1\"/><c:other/>"), out LineReadDetails details, out _);
        Assert.AreEqual(2, details.PreservedElements.Length);
        Assert.AreEqual("ln", details.PreservedElements[0].Parent);
        Assert.Contains("<a:mystery", details.PreservedElements[0].Xml);
        Assert.AreEqual("ln", details.PreservedElements[1].Parent);
        Assert.Contains("other", details.PreservedElements[1].Xml);
    }

    // ---- order, position and containers ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Children_InAnyOrder_MapTheSame()
    {
        LineProperties inOrder = ReadLine(Ln("w=\"1\"", "<a:solidFill>" + Red + "</a:solidFill><a:prstDash val=\"dot\"/><a:miter lim=\"1\"/><a:headEnd type=\"oval\"/><a:tailEnd type=\"arrow\"/>"));
        LineProperties shuffled = ReadLine(Ln("w=\"1\"", "<a:tailEnd type=\"arrow\"/><a:headEnd type=\"oval\"/><a:miter lim=\"1\"/><a:prstDash val=\"dot\"/><a:solidFill>" + Red + "</a:solidFill>"));
        Assert.AreEqual(inOrder, shuffled);
        Assert.AreEqual(
            new LineProperties(
                new Length(1),
                fill: new SolidFill(s_red),
                dash: new PresetDash(PresetLineDash.Dot),
                join: LineJoin.Miter(new Ratio(1)),
                head: new LineEnd(LineEndType.Oval),
                tail: new LineEnd(LineEndType.Arrow)),
            inOrder);
    }

    [TestMethod]
    [DataRow("<a:ln w=\"5\"/>", "ln")]
    [DataRow("<a:lnL w=\"5\"/>", "lnL")]
    [DataRow("<a:lnR w=\"5\"/>", "lnR")]
    [DataRow("<a:lnT w=\"5\"/>", "lnT")]
    [DataRow("<a:lnB w=\"5\"/>", "lnB")]
    [DataRow("<a:lnTlToBr w=\"5\"/>", "lnTlToBr")]
    [DataRow("<a:lnBlToTr w=\"5\"/>", "lnBlToTr")]
    public void Read_ServesEveryElementOfTheLineType(string element, string localName)
    {
        using var h = new Harness("<a:tcPr>" + element + "</a:tcPr>");
        LineReadResult result = h.ReadLine();
        Assert.AreEqual(new Length(5), result.Line.Width);
        Assert.AreEqual("Element:" + localName, h.Position());
    }

    [TestMethod]
    [DataRow("<p:spPr><a:prstGeom prst=\"rect\"/><a:solidFill>RED</a:solidFill>{0}<a:effectLst/></p:spPr>")]
    [DataRow("<p:grpSpPr>{0}</p:grpSpPr>")]
    [DataRow("<a:tcPr><a:lnL/>{0}</a:tcPr>")]
    [DataRow("<a:rPr lang=\"en-US\">{0}<a:solidFill>RED</a:solidFill><a:latin typeface=\"Arial\"/></a:rPr>")]
    [DataRow("<a:lnStyleLst>{0}</a:lnStyleLst>")]
    [DataRow("<c:spPr>{0}</c:spPr>")]
    public void Container_EveryOwnerReadsTheSameRecord(string container)
    {
        string line = "<a:ln w=\"19050\" cap=\"rnd\"><a:solidFill>" + Red + "</a:solidFill><a:prstDash val=\"sysDash\"/><a:round/></a:ln>";
        string xml = string.Format(System.Globalization.CultureInfo.InvariantCulture, container.Replace("RED", Red, StringComparison.Ordinal), line);
        using var h = new Harness(xml);
        h.MoveTo(static reader => reader.NodeType == XmlNodeType.Element && reader.LocalName == "ln");
        Assert.IsTrue(LineReader.IsLine(h.Reader));
        LineReadResult result = h.ReadHere();
        Assert.AreEqual(
            new LineProperties(new Length(19_050), LineCap.Round, fill: new SolidFill(s_red), dash: new PresetDash(PresetLineDash.SystemDash), join: LineJoin.Round),
            result.Line);
    }

    [TestMethod]
    public void Position_OnReturnIsOnTheEndTagOfANonEmptyLine()
    {
        using var h = new Harness("<p:spPr><a:ln w=\"1\"><a:noFill/></a:ln><a:effectLst/></p:spPr>");
        _ = h.ReadLine();
        Assert.AreEqual("EndElement:ln", h.Position());
        Assert.AreEqual("effectLst", h.NextElement());
    }

    [TestMethod]
    public void Position_OnReturnIsOnTheStartTagOfAnEmptyLine()
    {
        using var h = new Harness("<p:spPr><a:ln w=\"1\"/><a:effectLst/></p:spPr>");
        _ = h.ReadLine();
        Assert.AreEqual("Element:ln", h.Position());
        Assert.AreEqual("effectLst", h.NextElement());
    }

    [TestMethod]
    public void Position_AfterEveryKindOfChild_IsOnTheEndOfTheLine()
    {
        string children = "<a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs></a:gsLst></a:gradFill><a:custDash><a:ds d=\"1\" sp=\"1\"/></a:custDash><a:miter/>"
            + "<a:headEnd type=\"oval\"/><a:tailEnd/><a:extLst><a:ext uri=\"{1}\"/></a:extLst><a:unknown><a:deep/></a:unknown>";
        using var h = new Harness("<p:spPr><a:ln>" + children + "</a:ln><a:effectLst/></p:spPr>");
        _ = h.ReadLine();
        Assert.AreEqual("EndElement:ln", h.Position());
        Assert.AreEqual("effectLst", h.NextElement());
    }

    [TestMethod]
    public void Read_InStrictNamespaces_MapsTheSameRecord()
    {
        using var h = new Harness(
            "<a:ln w=\"12700\" cap=\"rnd\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:prstDash val=\"dash\"/><a:round/><a:tailEnd type=\"triangle\"/></a:ln>",
            ConformanceClass.Strict);
        LineReadResult result = h.ReadLine();
        h.Sink.AssertNone();
        Assert.AreEqual(
            new LineProperties(
                new Length(12_700),
                LineCap.Round,
                fill: new SolidFill(s_red),
                dash: new PresetDash(PresetLineDash.Dash),
                join: LineJoin.Round,
                tail: new LineEnd(LineEndType.Triangle)),
            result.Line);
    }

    [TestMethod]
    public void Details_RememberTheAttributesThatTheModelCannotTellFromADefault()
    {
        using var h = new Harness(Ln("w=\"1\" cap=\"flat\"", "<a:noFill/><a:prstDash val=\"dot\"/><a:bevel/><a:headEnd type=\"arrow\" w=\"sm\" len=\"lg\"/><a:tailEnd type=\"none\"/>"));
        LineReadResult result = h.ReadLine();
        h.Sink.AssertCodes();
        Assert.IsFalse(result.Details.IsEmpty, "a written prstDash@val and end types are remembered");
        Assert.IsTrue(result.Details.Fill.IsEmpty);
    }

    // ---- API contract -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void IsLine_RecognizesOnlyADrawingMlLnElement()
    {
        using var h = new Harness("<a:ln/><p:ln/><a:lnL/>");
        h.MoveTo(static reader => reader.NodeType == XmlNodeType.Element && reader.LocalName == "ln" && reader.Depth == 1);
        Assert.IsTrue(LineReader.IsLine(h.Reader));
        h.MoveTo(static reader => reader.NodeType == XmlNodeType.Element && reader.LocalName == "ln" && reader.NamespaceURI == P);
        Assert.IsFalse(LineReader.IsLine(h.Reader));
        h.MoveTo(static reader => reader.NodeType == XmlNodeType.Element && reader.LocalName == "lnL");
        Assert.IsFalse(LineReader.IsLine(h.Reader));
    }

    [TestMethod]
    public void Read_OnAnythingButAnElement_Throws()
    {
        using var h = new Harness("<a:ln/>");
        h.MoveTo(static reader => reader.NodeType == XmlNodeType.EndElement);
        var context = new PptxReadContext(new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink())));
        _ = Assert.ThrowsExactly<ArgumentException>(() => LineReader.Read(context, h.Reader));
    }

    [TestMethod]
    public void Read_WithNullArguments_Throws()
    {
        using var h = new Harness("<a:ln/>");
        var context = new PptxReadContext(new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink())));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => LineReader.Read(null!, h.Reader));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => LineReader.Read(context, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => LineReader.IsLine(null!));
    }
}
