// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.InkML;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.InkML;

/// <summary>
/// Tests of <see cref="InkMLWriter"/>, of the editing state of <see cref="InkShape"/> and of <see cref="ShapeCollection.AddInk"/> (T15.12.06, FR-MED-187, SR-MED-070,
/// SR-MED-073, IR-MED-003).
/// </summary>
/// <remarks>
/// An expected part is the original text with the edit made by hand, so that a byte that changes anywhere else fails the test. Values follow from 1 cm = 360,000 EMU: with
/// 1,000 units per centimetre one unit is 360 EMU.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-187")]
[Requirement("SR-MED-070")]
[Requirement("SR-MED-073")]
[Requirement("IR-MED-003")]
public sealed class InkMLWriterTests
{
    private const string Part = "/ppt/ink/ink1.xml";
    private static readonly XNamespace s_ink = InkMLReader.Namespace;
    private static readonly Guid s_seed = new("3b0f7a14-6d52-4c8e-9a71-d05e2f6b8c93");

    // What a writer could spoil: single quotes, references, a comment and a CDATA section that hold tags, characters outside ASCII, vendor markup, and point data in
    // difference form with irregular white space.
    private const string Quirky =
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
        + "<inkml:ink xmlns:inkml='http://www.w3.org/2003/InkML' xmlns:v=\"urn:vendor\" v:note='a &gt; b'>\n"
        + "  <!-- <inkml:trace>1 2</inkml:trace> -->\n"
        + "  <inkml:definitions >\n"
        + "    <inkml:context xml:id=\"ctx0\"><inkml:inkSource xml:id=\"inkSrc0\"><inkml:traceFormat>"
        + "<inkml:channel name=\"X\" type=\"integer\" max=\"32767\" units=\"cm\"/><inkml:channel name=\"Y\" type=\"integer\" max=\"32767\" units=\"cm\"/>"
        + "<inkml:channel name=\"F\" type=\"integer\" max=\"1023\" units=\"dev\"/></inkml:traceFormat><inkml:channelProperties>"
        + "<inkml:channelProperty channel=\"X\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/><inkml:channelProperty channel=\"Y\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/>"
        + "</inkml:channelProperties></inkml:inkSource></inkml:context>\n"
        + "    <inkml:brush xml:id=\"br0\"><inkml:brushProperty name=\"width\" value=\"0.05\" units=\"cm\"/><inkml:brushProperty name=\"height\" value=\"0.05\" units=\"cm\"/>"
        + "<inkml:brushProperty name=\"color\" value=\"#E71224\"/><inkml:brushProperty name=\"transparency\" value=\"128\"/><inkml:brushProperty name=\"vendorGlow\" value=\"7\"/></inkml:brush>\n"
        + "  </inkml:definitions>\n"
        + "  <inkml:traceGroup xml:id=\"g1\"><inkml:annotation type=\"note\">caf\u00E9 <![CDATA[<inkml:trace>]]> \u7B14</inkml:annotation>\n"
        + "    <inkml:trace xml:id='t1'  contextRef='#ctx0' brushRef='#br0'>10 20 300,  '1'1'10,1 1 0</inkml:trace>\n"
        + "  </inkml:traceGroup>\n"
        + "  <inkml:trace xml:id=\"t2\" contextRef=\"#ctx0\" brushRef=\"#br0\" v:seen=\"1\">1 2 3</inkml:trace>\n"
        + "  <v:extra>\u00FC</v:extra>\n"
        + "</inkml:ink>\n<!-- end -->";

    private const string Trace1 = "<inkml:trace xml:id='t1'  contextRef='#ctx0' brushRef='#br0'>10 20 300,  '1'1'10,1 1 0</inkml:trace>";
    private const string Trace2 = "<inkml:trace xml:id=\"t2\" contextRef=\"#ctx0\" brushRef=\"#br0\" v:seen=\"1\">1 2 3</inkml:trace>";

    // ---- fixtures

    private static InkDocument ReadDocument(byte[] part)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream(part);
        InkDocument? document = InkMLReader.Read(stream, scope, Part);
        Assert.IsNotNull(document);
        Assert.AreEqual(0, sink.Count);
        return document;
    }

    private static InkShape Load(string xml)
    {
        return Load(Encoding.UTF8.GetBytes(xml));
    }

    // The shape a reader makes of the part. Trace n has the single point (n × 360, n × 360), since the writer must not look at the points of traces that were read.
    private static InkShape Load(byte[] part)
    {
        InkDocument document = ReadDocument(part);
        var traces = new List<InkTrace>();
        foreach (InkTraceElement element in document.Traces)
        {
            traces.Add(new InkTrace(element.Id, BrushPropertyMapper.Map(element.Brush).Brush, Points((traces.Count * 360, traces.Count * 360)), null, null));
        }

        var shape = new InkShape(
            new PartReference("rId9", "urn:as-read", Part, "application/inkml+xml"),
            traces,
            [.. document.Brushes.Select(static brush => BrushPropertyMapper.Map(brush).Brush)]);
        shape.SetSource(new InkPartSource(part, document, document.Traces));
        return shape;
    }

    private static InkPoint[] Points(params (long X, long Y)[] coordinates)
    {
        return [.. coordinates.Select(static c => new InkPoint(new Length(c.X), new Length(c.Y), null, null))];
    }

    private static InkPoint Point(long x, long y, float? pressure = null, double? milliseconds = null)
    {
        return new InkPoint(new Length(x), new Length(y), pressure, milliseconds is { } time ? TimeSpan.FromMilliseconds(time) : null);
    }

    private static InkBrush Pen(string? id = null, string color = "FF0000", long width = 18_000)
    {
        return new InkBrush(id, ColorSpec.FromHex(color), new Length(width), new Length(width), InkTip.Ellipse, new Ratio(0), false, false, false, true, InkEffect.None, null);
    }

    private static InkTrace Trace(InkBrush brush, params InkPoint[] points)
    {
        return new InkTrace(null, brush, points, null, null);
    }

    private static string Write(InkShape shape)
    {
        return Encoding.UTF8.GetString(InkMLWriter.Write(shape).Span);
    }

    private static XElement ById(string xml, string id)
    {
        return XDocument.Parse(xml).Descendants().Single(e => (string?)e.Attribute(XNamespace.Xml + "id") == id);
    }

    private static string Properties(XElement brush)
    {
        return string.Join(' ', brush.Elements(s_ink + "brushProperty").Select(static p => (string?)p.Attribute("name") + "=" + (string?)p.Attribute("value") + (string?)p.Attribute("units")));
    }

    // The rules of [MS-ODRAWXML] section 2.1.4 for what Office reads: every trace names a context and a brush that the definitions hold.
    private static void AssertOfficeReferences(string xml)
    {
        var document = XDocument.Parse(xml);
        string[] ids = [.. document.Descendants().Select(static e => (string?)e.Attribute(XNamespace.Xml + "id")).OfType<string>()];
        CollectionAssert.AllItemsAreUnique(ids);
        foreach (XElement trace in document.Descendants(s_ink + "trace"))
        {
            foreach ((string attribute, string element) in new[] { ("contextRef", "context"), ("brushRef", "brush") })
            {
                string reference = (string)trace.Attribute(attribute)!;
                Assert.AreEqual('#', reference[0]);
                XElement target = document.Descendants(s_ink + element).Single(e => (string?)e.Attribute(XNamespace.Xml + "id") == reference[1..]);
                Assert.AreEqual(s_ink + "definitions", target.Parent!.Name);
            }
        }
    }

    // ---- what was not edited

    [TestMethod]
    public void UneditedInk_IsTheOriginalPart()
    {
        byte[] part = Encoding.UTF8.GetBytes(Quirky);
        InkShape shape = Load(part);

        Assert.IsFalse(InkMLWriter.IsEdited(shape));
        CollectionAssert.AreEqual(part, InkMLWriter.Write(shape).ToArray());
    }

    [TestMethod]
    public void EditsThatCancelOut_GiveTheOriginalPart()
    {
        InkShape shape = Load(Quirky);
        InkBrush original = shape.Traces[0].Brush;

        InkTrace added = shape.AddTrace(Points((0, 0)), Pen());
        shape.RemoveTrace(added);
        shape.SetBrush(shape.Traces[0], Pen());
        Assert.IsTrue(InkMLWriter.IsEdited(shape));
        shape.SetBrush(shape.Traces[0], original);

        Assert.IsFalse(InkMLWriter.IsEdited(shape));
        Assert.AreEqual(Quirky, Write(shape));
    }

    // ---- new traces in a part that was read

    [TestMethod]
    public void AddedTrace_IsTheOnlyChange_AndUsesTheContextOfThePart()
    {
        InkShape shape = Load(Quirky);
        _ = shape.AddTrace([Point(3600, 7200, 512f), Point(3960, 7740, null)], shape.Traces[0].Brush);

        // 3600 / 360 = 10; 7740 / 360 = 21.5, rounded away from zero; a point without pressure has half of the maximum of F, 511.5.
        string added = "<inkml:trace xml:id=\"t3\" contextRef=\"#ctx0\" brushRef=\"#br0\">10 20 512, 11 22 512</inkml:trace>";
        string actual = Write(shape);
        Assert.AreEqual(Quirky.Replace("</inkml:ink>", added + "</inkml:ink>", StringComparison.Ordinal), actual);
        AssertOfficeReferences(actual);
    }

    [TestMethod]
    public void AddedTrace_ReadsBackWithTheReaderAndTheDecoder()
    {
        InkShape shape = Load(Quirky);
        _ = shape.AddTrace([Point(360_000, 720_000, 5f), Point(0, 360, 6f)], Pen("mine", "123456", 36_000));

        InkDocument document = ReadDocument(InkMLWriter.Write(shape).ToArray());
        Assert.HasCount(3, document.Traces);
        InkTraceData data = TraceDataDecoder.Decode(document.Traces[2]);
        Assert.AreEqual(InkTraceDataStatus.Complete, data.Status);
        CollectionAssert.AreEqual(new double[] { 1000, 2000, 5, 0, 1, 6 }, data.Values.ToArray());
        Assert.AreEqual(Pen("mine", "123456", 36_000), BrushPropertyMapper.Map(document.Traces[2].Brush).Brush);
    }

    // The context ctx0 of the part with a canvas transform.
    private static string WithTransform(string rows)
    {
        return Quirky.Replace(
            "</inkml:inkSource></inkml:context>",
            "</inkml:inkSource><inkml:canvasTransform><inkml:mapping type=\"affine\"><inkml:affine>" + rows + "</inkml:affine></inkml:mapping></inkml:canvasTransform></inkml:context>",
            StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("2 0 100, 0 2 -50", 43_200L, -3_600L, "10 20 1", DisplayName = "scaled and moved: (2 × 10 + 100) × 360, (2 × 20 - 50) × 360")]
    [DataRow("0 -1 0, 1 0 0", -7_200L, 3_600L, "10 20 1", DisplayName = "turned by 90 degrees: -20 × 360, 10 × 360")]
    public void AddedTrace_GoesThroughTheInverseOfTheCanvasTransform(string rows, long x, long y, string expected)
    {
        string part = WithTransform(rows);
        InkShape shape = Load(part);
        _ = shape.AddTrace([Point(x, y, 1f)], shape.Traces[0].Brush);

        string added = "<inkml:trace xml:id=\"t3\" contextRef=\"#ctx0\" brushRef=\"#br0\">" + expected + "</inkml:trace>";
        Assert.AreEqual(part.Replace("</inkml:ink>", added + "</inkml:ink>", StringComparison.Ordinal), Write(shape));
    }

    [TestMethod]
    [DataRow("1 1 0, 1 1 0", DisplayName = "singular")]
    [DataRow("1000 0 0, 0 1000 0", DisplayName = "whole numbers are 1 cm apart after the transform")]
    public void TransformThatWouldLoseThePoints_IsLeftAlone_AndTheTraceGetsAContextWithoutOne(string rows)
    {
        string part = WithTransform(rows);
        InkShape shape = Load(part);
        _ = shape.AddTrace([Point(3_600, 7_200, 1f)], shape.Traces[0].Brush);

        string xml = Write(shape);
        AssertOfficeReferences(xml);
        Assert.AreEqual("10 20 1", ById(xml, "t3").Value);
        Assert.AreEqual("#ctx1", (string?)ById(xml, "t3").Attribute("contextRef"));
        Assert.IsNull(ById(xml, "ctx1").Element(s_ink + "canvasTransform"));
        Assert.AreEqual("1023", (string?)ById(xml, "ctx1").Descendants(s_ink + "channel").Single(static c => (string?)c.Attribute("name") == "F").Attribute("max"), "F keeps its scale.");

        // Without the two insertions the text is the one that was read.
        int context = xml.IndexOf("<inkml:context xml:id=\"ctx1\"", StringComparison.Ordinal);
        int contextEnd = xml.IndexOf("</inkml:definitions>", StringComparison.Ordinal);
        int trace = xml.IndexOf("<inkml:trace xml:id=\"t3\"", StringComparison.Ordinal);
        Assert.AreEqual(part, xml[..context] + xml[contextEnd..trace] + xml[xml.IndexOf("</inkml:ink>", StringComparison.Ordinal)..]);
    }

    [TestMethod]
    public void TransformThatScalesUp_IsStillUsed_WhereItsNumbersHoldThePoints()
    {
        InkShape shape = Load(WithTransform("1000 0 0, 0 1000 0"));
        _ = shape.AddTrace([Point(720_000, 360_000, 1f)], shape.Traces[0].Brush);

        Assert.AreEqual("2 1 1", ById(Write(shape), "t3").Value);
    }

    [TestMethod]
    public void AddedTrace_WritesTimesInTheUnitOfTheContext()
    {
        string part = Quirky.Replace(
            "<inkml:channel name=\"F\" type=\"integer\" max=\"1023\" units=\"dev\"/>",
            "<inkml:channel name=\"T\" type=\"decimal\" units=\"s\"/>",
            StringComparison.Ordinal);
        InkShape shape = Load(part);
        _ = shape.AddTrace([Point(0, 0, null, 0), Point(360, 0, null, 8)], shape.Traces[0].Brush);

        Assert.AreEqual("0 0 0, 1 0 0.008", ById(Write(shape), "t3").Value);
    }

    [TestMethod]
    [DataRow(-1L, 0L, null, DisplayName = "pressure in a context without F")]
    [DataRow(0L, 0L, 5.0, DisplayName = "times in a context without T")]
    [DataRow(0L, 20_000_000L, null, DisplayName = "outside the range of the channel")]
    public void TraceThatTheContextCannotExpress_GetsANewContextInThePowerPointLayout(long pressure, long y, double? milliseconds)
    {
        bool force = pressure < 0;
        string part = force ? Quirky.Replace("<inkml:channel name=\"F\" type=\"integer\" max=\"1023\" units=\"dev\"/>", string.Empty, StringComparison.Ordinal) : Quirky;
        InkShape shape = Load(part);
        _ = shape.AddTrace([Point(360, y, force ? 40_000f : null, milliseconds)], shape.Traces[0].Brush);

        string xml = Write(shape);
        AssertOfficeReferences(xml);
        Assert.AreEqual("#ctx1", (string?)ById(xml, "t3").Attribute("contextRef"));
        string expected = "1 " + (y / 360.0).ToString("0", CultureInfo.InvariantCulture) + (force ? " 32767" : string.Empty) + (milliseconds is null ? string.Empty : " 5");
        Assert.AreEqual(expected, ById(xml, "t3").Value);

        XElement context = ById(xml, "ctx1");
        Assert.AreEqual("X Y" + (force ? " F" : string.Empty) + (milliseconds is null ? string.Empty : " T"), string.Join(' ', context.Descendants(s_ink + "channel").Select(static c => (string?)c.Attribute("name"))));
        Assert.AreEqual("inkSrc1", (string?)context.Element(s_ink + "inkSource")!.Attribute(XNamespace.Xml + "id"));
        Assert.Contains(Trace1, xml);
        Assert.Contains(Trace2, xml);
    }

    [TestMethod]
    public void PartWithADefaultNamespace_GetsElementsWithoutPrefix_InItsEmptyDefinitions()
    {
        InkShape shape = Load("<ink xmlns=\"http://www.w3.org/2003/InkML\"><definitions /><trace>1 2</trace></ink>");
        _ = shape.AddTrace(Points((360, 720)), Pen());

        string xml = Write(shape);
        Assert.StartsWith("<ink xmlns=\"http://www.w3.org/2003/InkML\"><definitions ><context xml:id=\"ctx0\">", xml);
        Assert.Contains("</brush></definitions><trace>1 2</trace><trace xml:id=\"t1\" contextRef=\"#ctx0\" brushRef=\"#br0\">1 2</trace></ink>", xml);
        Assert.HasCount(2, ReadDocument(Encoding.UTF8.GetBytes(xml)).Traces);
    }

    [TestMethod]
    public void PartWithoutDefinitions_GetsThemFirst()
    {
        InkShape shape = Load("<ink xmlns=\"http://www.w3.org/2003/InkML\"><trace>1 2</trace></ink>");
        shape.SetBrush(shape.Traces[0], Pen());

        Assert.AreEqual(
            "<ink xmlns=\"http://www.w3.org/2003/InkML\"><definitions><brush xml:id=\"br0\"><brushProperty name=\"width\" value=\"0.05\" units=\"cm\"/>"
            + "<brushProperty name=\"height\" value=\"0.05\" units=\"cm\"/><brushProperty name=\"color\" value=\"#FF0000\"/></brush></definitions><trace brushRef=\"#br0\">1 2</trace></ink>",
            Write(shape));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "little-endian")]
    [DataRow(true, DisplayName = "big-endian")]
    public void Utf16Part_StaysUtf16_ByteForByte(bool bigEndian)
    {
        var encoding = new UnicodeEncoding(bigEndian, byteOrderMark: true);
        string original = Quirky.Replace("UTF-8", "UTF-16", StringComparison.Ordinal);
        InkShape shape = Load([.. encoding.GetPreamble(), .. encoding.GetBytes(original)]);
        shape.RemoveTrace(shape.Traces[1]);

        byte[] expected = [.. encoding.GetPreamble(), .. encoding.GetBytes(original.Replace(Trace2, string.Empty, StringComparison.Ordinal))];
        CollectionAssert.AreEqual(expected, InkMLWriter.Write(shape).ToArray());
    }

    // ---- brushes

    [TestMethod]
    public void ChangedBrush_IsANewDefinitionThatKeepsWhatTheModelDoesNotShow()
    {
        InkShape shape = Load(Quirky);
        shape.SetBrush(shape.Traces[1], shape.Traces[1].Brush with { Color = ColorSpec.FromHex("00B050") });

        string xml = Write(shape);
        string definition = "<inkml:brush xml:id=\"br1\"><inkml:brushProperty name=\"width\" value=\"0.05\" units=\"cm\"/><inkml:brushProperty name=\"height\" value=\"0.05\" units=\"cm\"/>"
            + "<inkml:brushProperty name=\"color\" value=\"#00B050\"/><inkml:brushProperty name=\"transparency\" value=\"128\"/><inkml:brushProperty name=\"vendorGlow\" value=\"7\"/></inkml:brush>";
        string expected = Quirky
            .Replace("</inkml:definitions>", definition + "</inkml:definitions>", StringComparison.Ordinal)
            .Replace(Trace2, Trace2.Replace("#br0", "#br1", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.AreEqual(expected, xml);
        AssertOfficeReferences(xml);
    }

    [TestMethod]
    public void ChangedBrush_WritesEachChangedProperty()
    {
        InkShape shape = Load(Quirky);
        InkBrush brush = shape.Traces[0].Brush with
        {
            Width = new Length(180_000),
            Height = new Length(90_000),
            Transparency = new Ratio(40_000),
            Tip = InkTip.Rectangle,
            IsHighlighter = true,
            IgnorePressure = true,
            AntiAliased = false,
            FitToCurve = true,
            Effect = InkEffect.RainbowGlitter,
        };
        shape.SetBrush(shape.Traces[0], brush);

        // 40% of 255 is 102.
        Assert.AreEqual(
            "width=0.5cm height=0.25cm color=#E71224 transparency=102 vendorGlow=7 tip=rectangle rasterOp=maskPen ignorePressure=true antiAliased=false fitToCurve=true inkEffects=rainbow",
            Properties(ById(Write(shape), "br1")));
    }

    [TestMethod]
    public void EqualBrushes_ShareOneDefinition()
    {
        InkShape shape = Load(Quirky);
        _ = shape.AddTrace(Points((0, 0)), Pen());
        _ = shape.AddTrace(Points((360, 0)), Pen());
        shape.SetBrush(shape.Traces[0], Pen());

        string xml = Write(shape);
        Assert.HasCount(2, XDocument.Parse(xml).Descendants(s_ink + "brush"));
        Assert.AreEqual(3, XDocument.Parse(xml).Descendants(s_ink + "trace").Count(static t => (string?)t.Attribute("brushRef") == "#br1"));
    }

    [TestMethod]
    public void BrushThatHidesSomething_IsNotReusedForAnotherBrush()
    {
        // br0 has a property the model does not show, so a brush that only looks like it gets a definition of its own.
        InkShape shape = Load(Quirky);
        _ = shape.AddTrace(Points((0, 0)), shape.Traces[0].Brush with { Id = null });

        Assert.AreEqual("#br1", (string?)ById(Write(shape), "t3").Attribute("brushRef"));
    }

    [TestMethod]
    public void ThemeColor_IsResolved()
    {
        InkShape shape = Load(Quirky);
        shape.SetBrush(shape.Traces[0], Pen() with { Color = ColorSpec.FromScheme(SchemeColor.Accent1) });

        byte[] part = InkMLWriter.Write(shape, new Theme()).ToArray();
        Assert.Contains("color=#4472C4", Properties(ById(Encoding.UTF8.GetString(part), "br1")));
    }

    private sealed class Theme : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return slot == SchemeColor.Accent1 ? ColorSpec.FromHex("4472C4") : null;
        }
    }

    // ---- removed traces

    [TestMethod]
    public void RemovedTrace_TakesTheGroupThatItLeavesEmpty()
    {
        InkShape shape = Load(Quirky);
        shape.RemoveTrace(shape.Traces[0]);

        int start = Quirky.IndexOf("<inkml:traceGroup", StringComparison.Ordinal);
        int end = Quirky.IndexOf("</inkml:traceGroup>", StringComparison.Ordinal) + "</inkml:traceGroup>".Length;
        Assert.AreEqual(Quirky.Remove(start, end - start), Write(shape));
    }

    [TestMethod]
    public void RemovedTrace_LeavesNoReferenceToIt()
    {
        InkShape shape = Load(
            "<ink xmlns=\"http://www.w3.org/2003/InkML\"><trace xml:id=\"a\" continuation=\"begin\">1 1</trace><trace xml:id=\"b\" continuation=\"middle\" priorRef=\"#a\">2 2</trace>"
            + "<trace xml:id=\"c\" continuation=\"end\" priorRef=\"#b\">3 3</trace><traceView traceDataRef=\"#a\"/><traceView traceDataRef=\"#c\"/></ink>");
        shape.RemoveTrace(shape.Traces[0]);
        Assert.AreEqual(
            "<ink xmlns=\"http://www.w3.org/2003/InkML\"><trace xml:id=\"b\" continuation=\"begin\">2 2</trace>"
            + "<trace xml:id=\"c\" continuation=\"end\" priorRef=\"#b\">3 3</trace><traceView traceDataRef=\"#c\"/></ink>",
            Write(shape));

        shape.RemoveTrace(shape.Traces[0]);
        Assert.AreEqual("<ink xmlns=\"http://www.w3.org/2003/InkML\"><trace xml:id=\"c\">3 3</trace><traceView traceDataRef=\"#c\"/></ink>", Write(shape));
    }

    [TestMethod]
    public void SourceOfAnotherPart_IsRefused()
    {
        InkDocument document = ReadDocument(Encoding.UTF8.GetBytes(Quirky));
        InkTrace[] traces = [Trace(Pen(), Point(0, 0)), Trace(Pen(), Point(0, 0))];
        var shape = new InkShape(new PartReference("rId9", "urn:as-read", Part, "application/inkml+xml"), traces, []);
        shape.SetSource(new InkPartSource(Encoding.UTF8.GetBytes("<ink xmlns=\"http://www.w3.org/2003/InkML\"><trace>1 1</trace></ink>"), document, document.Traces));
        shape.RemoveTrace(shape.Traces[0]);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => InkMLWriter.Write(shape));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new InkPartSource(default, document, [document.Traces[1], document.Traces[0]]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shape.SetSource(new InkPartSource(default, document, document.Traces)));
    }

    // ---- AddInk

    [TestMethod]
    public void AddInk_WithoutBounds_FramesTheInkWhereItIs()
    {
        var tree = new ShapeTree();
        InkShape ink = tree.Shapes.AddInk([Trace(Pen(), Point(100_000, 200_000), Point(460_000, 920_000))]);

        // The box of the points, 360,000 by 720,000 EMU, and the step of 360 EMU that PowerPoint counts on top, so that it scales by exactly 1.
        DeclaredTransform transform = ink.DeclaredTransform!;
        Assert.AreEqual(new Point2D(new Length(100_000), new Length(200_000)), transform.Offset);
        Assert.AreEqual(new Size2D(new Length(360_360), new Length(720_360)), transform.Extent);
        CollectionAssert.AreEqual(Points((0, 0), (360_000, 720_000)), ink.Traces[0].Points.ToArray());
        Assert.AreEqual(new InkFrameMapping(0, 0, 1, 1, 360_360, 720_360), ink.GetFrameMapping(transform.Extent!.Value));
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml", ink.Target.RelationshipType);
        Assert.AreEqual("application/inkml+xml", ink.Target.ContentType);
        Assert.IsTrue(ink.IsNewPart);
        Assert.AreSame(ink, tree.Shapes[^1]);
    }

    [TestMethod]
    public void AddInk_WritesAWholePart()
    {
        InkShape ink = new ShapeTree().Shapes.AddInk([Trace(Pen(), Point(0, 0, 100f, 0), Point(360_000, 720_000, 200f, 8))]);

        // The first point is on the corner of the frame.
        const string Expected = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<inkml:ink xmlns:inkml=\"http://www.w3.org/2003/InkML\"><inkml:definitions>"
            + "<inkml:context xml:id=\"ctx0\"><inkml:inkSource xml:id=\"inkSrc0\"><inkml:traceFormat>"
            + "<inkml:channel name=\"X\" type=\"integer\" min=\"-2147483648\" max=\"2147483647\" units=\"cm\"/><inkml:channel name=\"Y\" type=\"integer\" min=\"-2147483648\" max=\"2147483647\" units=\"cm\"/>"
            + "<inkml:channel name=\"F\" type=\"integer\" max=\"32767\" units=\"dev\"/><inkml:channel name=\"T\" type=\"integer\" max=\"2147483647\" units=\"dev\"/></inkml:traceFormat>"
            + "<inkml:channelProperties><inkml:channelProperty channel=\"X\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/><inkml:channelProperty channel=\"Y\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/>"
            + "<inkml:channelProperty channel=\"F\" name=\"resolution\" value=\"1\" units=\"1/dev\"/><inkml:channelProperty channel=\"T\" name=\"resolution\" value=\"1\" units=\"1/dev\"/></inkml:channelProperties>"
            + "</inkml:inkSource></inkml:context><inkml:brush xml:id=\"br0\"><inkml:brushProperty name=\"width\" value=\"0.05\" units=\"cm\"/><inkml:brushProperty name=\"height\" value=\"0.05\" units=\"cm\"/>"
            + "<inkml:brushProperty name=\"color\" value=\"#FF0000\"/></inkml:brush></inkml:definitions>"
            + "<inkml:trace xml:id=\"t1\" contextRef=\"#ctx0\" brushRef=\"#br0\">0 0 100 0, 1000 2000 200 8</inkml:trace></inkml:ink>";
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            // The test host has the invariant culture only, so the separators that would spoil the numbers are set by hand.
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = culture;
            Assert.AreEqual(Expected, Write(ink));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        AssertOfficeReferences(Expected);
        Assert.HasCount(1, ReadDocument(Encoding.UTF8.GetBytes(Expected)).Traces);
    }

    [TestMethod]
    public void AddInk_WithBounds_FillsThemWithThePoints()
    {
        var bounds = new Rect2D(new Length(1_000_000), new Length(2_000_000), new Length(720_360), new Length(1_440_360));
        InkShape ink = new ShapeTree().Shapes.AddInk([Trace(Pen(), Point(5, 7), Point(360_005, 720_007))], bounds);

        // The points get the bounds less one step: 720,000 and 1,440,000 EMU. PowerPoint does not scale them again.
        DeclaredTransform transform = ink.DeclaredTransform!;
        Assert.AreEqual(new Point2D(new Length(1_000_000), new Length(2_000_000)), transform.Offset);
        Assert.AreEqual(new Size2D(new Length(720_360), new Length(1_440_360)), transform.Extent);
        CollectionAssert.AreEqual(Points((0, 0), (720_000, 1_440_000)), ink.Traces[0].Points.ToArray());
        Assert.AreEqual(new InkFrameMapping(0, 0, 1, 1, 720_360, 1_440_360), ink.GetFrameMapping(transform.Extent!.Value));
    }

    [TestMethod]
    public void AddInk_StraightStroke_IsCenteredInTheBounds()
    {
        var bounds = new Rect2D(Length.Zero, new Length(2_000_000), new Length(360_360), new Length(100_000));
        InkShape ink = new ShapeTree().Shapes.AddInk([Trace(Pen(), Point(0, 500), Point(360_000, 500))], bounds);

        // PowerPoint draws the line on the top edge of the frame, so that edge is in the middle: 50,000 below the top of the bounds. The frame must not be 0 high, or nothing would be scaled
        // when somebody makes it wider.
        Assert.AreEqual(new Point2D(Length.Zero, new Length(2_050_000)), ink.DeclaredTransform!.Offset);
        Assert.AreEqual(new Size2D(new Length(360_360), new Length(360)), ink.DeclaredTransform!.Extent);
    }

    [TestMethod]
    public void AddInk_IsOneChange_AndNamesTheShape()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        long before = presentation.Version;
        InkShape ink = tree.Shapes.AddInk([Trace(Pen(), Point(0, 0))]);

        Assert.AreEqual(before + 1, presentation.Version);
        Assert.AreEqual("Ink " + (ink.Id - 1).ToString(CultureInfo.InvariantCulture), ink.Name);
        Assert.AreNotEqual(ink.Id, tree.Shapes.AddInk([Trace(Pen(), Point(0, 0))]).Id);
    }

    [TestMethod]
    public void AddInk_RefusesWhatIsNotInk()
    {
        ShapeCollection shapes = new ShapeTree().Shapes;
        InkTrace trace = Trace(Pen(), Point(0, 0));

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => shapes.AddInk(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => shapes.AddInk([null!]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddInk([]));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddInk([trace], new Rect2D(Length.Zero, Length.Zero, Length.Zero, new Length(5))));
        Assert.HasCount(0, shapes);
    }

    private static (Presentation Presentation, ShapeTree Tree) NewTree()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed, EnableHistory = true });
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        return (presentation, tree);
    }

    // ---- the frame after an edit

    // A frame at (100,000, 200,000) of 360,360 × 720,360 EMU grows by 360,000 EMU to the right of the ink. By hand: the center moves by 180,000 EMU along the x axis of the shape, which
    // points down when it is turned by 90 degrees. A flip changes nothing, since PowerPoint does not flip ink.
    [TestMethod]
    [DataRow(0, false, 100_000L, 200_000L, DisplayName = "upright")]
    [DataRow(90, false, -80_000L, 380_000L, DisplayName = "rotated")]
    [DataRow(0, true, 100_000L, 200_000L, DisplayName = "flipped")]
    public void FrameFollowsTheInk_SoThatOldStrokesStay(int degrees, bool flip, long x, long y)
    {
        InkShape ink = new ShapeTree().Shapes.AddInk([Trace(Pen(), Point(100_000, 200_000), Point(460_000, 920_000))]);
        DeclaredTransform declared = ink.DeclaredTransform! with { Rotation = Angle.FromDegrees(degrees), FlipHorizontal = flip };
        ink.DeclaredTransform = declared;

        InkTrace added = ink.AddTrace(Points((720_000, 0)), Pen());
        DeclaredTransform moved = ink.DeclaredTransform!;
        Assert.AreEqual(new Point2D(new Length(x), new Length(y)), moved.Offset);
        Assert.AreEqual(new Size2D(new Length(720_360), new Length(720_360)), moved.Extent);
        Assert.AreEqual(declared.Rotation, moved.Rotation);
        Assert.AreEqual(declared.FlipHorizontal, moved.FlipHorizontal);

        ink.RemoveTrace(added);
        Assert.AreSame(declared, ink.DeclaredTransform, "An edit that is taken back leaves the transform as declared.");
    }

    // Where PowerPoint draws each point of the ink on the slide: the frame mapping, then the rotation around the center of what the ink fills.
    private static (double X, double Y) OnSlide(InkShape ink, DeclaredTransform transform, InkPoint point)
    {
        InkFrameMapping mapping = ink.GetFrameMapping(transform.Extent!.Value)!.Value;
        (double x, double y) = mapping.ToFrame(point.X, point.Y);
        (double sin, double cos) = Math.SinCos((transform.Rotation ?? Angle.Zero).Degrees * Math.PI / 180.0);
        double dx = x - (mapping.Width / 2);
        double dy = y - (mapping.Height / 2);
        return (transform.Offset!.Value.X.Emu + (mapping.Width / 2) + (dx * cos) - (dy * sin), transform.Offset!.Value.Y.Emu + (mapping.Height / 2) + (dx * sin) + (dy * cos));
    }

    // The ink is 360,000 × 720,000 EMU with a pen of 18,000. The frames: of the points, of the strokes (one pen larger, which PowerPoint does not scale), and stretched.
    [TestMethod]
    [DataRow(360_360L, 720_360L, 0)]
    [DataRow(378_000L, 738_000L, 0)]
    [DataRow(378_000L, 738_000L, 20)]
    [DataRow(720_720L, 2_161_080L, 0)]
    [DataRow(720_720L, 2_161_080L, 20)]
    [DataRow(720_720L, 720_360L, -35)]
    public void Edits_LeaveTheOtherStrokesWhereTheyWere(long width, long height, int degrees)
    {
        InkShape ink = new ShapeTree().Shapes.AddInk([Trace(Pen(), Point(0, 0), Point(360_000, 720_000)), Trace(Pen(), Point(72_000, 144_000), Point(216_000, 360_000))]);
        var declared = new DeclaredTransform(new Point2D(new Length(1_000_000), new Length(2_000_000)), new Size2D(new Length(width), new Length(height)), Angle.FromDegrees(degrees), null, null);
        ink.DeclaredTransform = declared;
        InkPoint[] kept = [.. ink.Traces[1].Points];
        (double X, double Y)[] before = [.. kept.Select(point => OnSlide(ink, declared, point))];
        AssertSame("as declared");

        InkTrace added = ink.AddTrace(Points((-180_000, 900_000), (500_400, 36_000)), Pen(width: 36_000));
        AssertSame("a trace added");
        ink.RemoveTrace(ink.Traces[0]);
        AssertSame("a corner trace removed");
        ink.RemoveTrace(added);
        AssertSame("the added trace removed");
        ink.SetBrush(ink.Traces[0], Pen(width: 360));
        AssertSame("a thinner pen, which narrows the range without scale");

        void AssertSame(string step)
        {
            DeclaredTransform written = ink.DeclaredTransform!;
            for (int i = 0; i < kept.Length; i++)
            {
                // Half an EMU for each of the offset and the extent, which are whole numbers.
                (double x, double y) = OnSlide(ink, written, kept[i]);
                Assert.AreEqual(before[i].X, x, 1.5, step);
                Assert.AreEqual(before[i].Y, y, 1.5, step);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-SHP-051")]
    [Requirement("FR-SHP-056")]
    public void AddInk_GivesTheShapeItsFrame()
    {
        (Presentation _, ShapeTree tree) = NewTree();
        var bounds = new Rect2D(new Length(1_000_000), new Length(2_000_000), new Length(720_360), new Length(1_440_360));
        InkTrace trace = Trace(Pen(), Point(100_000, 200_000), Point(460_000, 920_000));

        InkShape placed = tree.Shapes.AddInk([trace], bounds);
        EffectiveValue<ShapeFrame> frame = placed.GetEffectiveFrame();
        Assert.AreEqual(bounds, frame.Value.Bounds);
        Assert.AreEqual(SourceLevel.Declared, frame.Source);
        Assert.AreSame(placed, frame.SourceNode);
        Assert.AreEqual(bounds, placed.GetSlideBounds());

        // Without bounds: the box of the points and the step of 360 EMU.
        InkShape ink = tree.Shapes.AddInk([trace]);
        var box = new Rect2D(new Length(100_000), new Length(200_000), new Length(360_360), new Length(720_360));
        Assert.AreEqual(box, ink.GetEffectiveFrame().Value.Bounds);
        Assert.AreEqual(box, ink.GetSlideBounds());
    }

    [TestMethod]
    [Requirement("FR-SHP-051")]
    public void AnEdit_MovesTheEffectiveFrameAtOnce_InOneChangeThatUndoTakesBack()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        InkShape ink = tree.Shapes.AddInk([Trace(Pen(), Point(100_000, 200_000), Point(460_000, 920_000))]);
        var before = new Rect2D(new Length(100_000), new Length(200_000), new Length(360_360), new Length(720_360));
        Assert.AreEqual(before, ink.GetSlideBounds());
        long version = presentation.Version;

        // 360,000 EMU to the right of the ink, which is 360,000 wide.
        _ = ink.AddTrace(Points((720_000, 0)), Pen());

        Assert.AreEqual(version + 1, presentation.Version);
        var after = new Rect2D(new Length(100_000), new Length(200_000), new Length(720_360), new Length(720_360));
        Assert.AreEqual(after, ink.GetEffectiveFrame().Value.Bounds);
        Assert.AreEqual(after, ink.GetSlideBounds());

        Assert.IsNotNull(presentation.History!.Undo());
        Assert.HasCount(1, ink.Traces);
        Assert.AreEqual(before, ink.GetSlideBounds());

        // The frame follows the next edit from where the undo left it.
        _ = ink.AddTrace(Points((720_000, 0)), Pen());
        Assert.AreEqual(after, ink.GetSlideBounds());
        Assert.IsNotNull(presentation.History!.Undo());
        Assert.IsNotNull(presentation.History!.Undo());
        Assert.HasCount(0, tree.Shapes, "AddInk is one step.");
    }

    [TestMethod]
    public void ATransformSetBetweenEdits_IsTheFrameOfTheInkAsItIsThen()
    {
        InkShape ink = new ShapeTree().Shapes.AddInk([Trace(Pen(), Point(0, 0), Point(360_000, 720_000))]);
        _ = ink.AddTrace(Points((720_000, 0)), Pen());

        // The ink is 720,000 × 720,000 EMU now. Moved, and drawn at twice its width; then a stroke that makes it half as wide again: 1,080,000, also doubled.
        // The two parts of the frame are set one by one, through the public property (T09.06.03).
        ink.Transform = new DeclaredTransform(new Point2D(new Length(5_000), new Length(6_000)), null, null, null, null);
        ink.Transform = new DeclaredTransform(null, new Size2D(new Length(1_440_720), new Length(720_360)), null, null, null);
        InkTrace last = ink.AddTrace(Points((1_080_000, 0)), Pen());
        Assert.AreEqual(new Rect2D(new Length(5_000), new Length(6_000), new Length(2_160_720), new Length(720_360)), ink.GetSlideBounds());

        // Ink without any trace keeps the frame, and the next stroke is placed as if the last ones were still there.
        ink.RemoveTrace(last);
        ink.RemoveTrace(ink.Traces[1]);
        ink.RemoveTrace(ink.Traces[0]);
        Assert.AreEqual(new Rect2D(new Length(5_000), new Length(6_000), new Length(1_440_720), new Length(720_360)), ink.GetSlideBounds());
        _ = ink.AddTrace(Points((0, 0), (360_000, 720_000)), Pen());
        Assert.AreEqual(new Rect2D(new Length(5_000), new Length(6_000), new Length(720_720), new Length(720_360)), ink.GetSlideBounds());
    }

    [TestMethod]
    public void Undo_BringsTheOriginalPartBack()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        InkShape shape = Load(Quirky);
        tree.Shapes.Insert(0, shape);
        shape.RemoveTrace(shape.Traces[0]);
        Assert.AreNotEqual(Quirky, Write(shape));

        Assert.IsNotNull(presentation.History!.Undo());
        Assert.HasCount(2, shape.Traces);
        Assert.AreEqual(Quirky, Write(shape));
    }
}
