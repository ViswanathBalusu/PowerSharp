// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the page buffer (T29.01.03, FR-SVG-013): what is recorded and replayed is written byte for byte as if it had been written to the
/// writer directly, names and structure are checked where they are recorded, and sealed buffers compare by structure.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgPageBufferTests
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    private static string WriteDirect(Action<SvgXmlWriter> body, int decimals = 3, DiagnosticsReporter? diagnostics = null)
    {
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false, decimals, diagnostics))
        {
            _ = writer.StartElement("svg", SvgNamespace).Attribute("xmlns:xlink", "http://www.w3.org/1999/xlink");
            body(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        return text.ToString();
    }

    private static string WriteBuffered(Action<SvgPageBuffer> body, int decimals = 3, DiagnosticsReporter? diagnostics = null)
    {
        var buffer = new SvgPageBuffer(decimals);
        body(buffer);
        return WriteDirect(writer => buffer.ReplayTo(writer), decimals, diagnostics);
    }

    // ------------------------------------------------------------------ replay equals writing directly

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void Replay_WritesTheSameBytesAsWritingToTheWriterDirectly()
    {
        string direct = WriteDirect(static w => w
            .StartElement("g").Attribute("id", "a&b").Attribute("x", 1.23456789).Attribute("n", 7).AttributeMatrix("transform", 1, 0, 0.5, 1, 12.3456789, -0.0000004)
            .StartElement("text").Attribute("xlink:href", "#t").Attribute("xml:lang", "en").Text("a < b & \"c\"\r\nline").EndElement()
            .StartElement("rect").EndElement()
            .StartElement("foreign", null).EndElement()
            .EndElement());

        string buffered = WriteBuffered(static b => b
            .StartElement("g").Attribute("id", "a&b").Attribute("x", 1.23456789).Attribute("n", 7).AttributeMatrix("transform", 1, 0, 0.5, 1, 12.3456789, -0.0000004)
            .StartElement("text").Attribute("xlink:href", "#t").Attribute("xml:lang", "en").Text("a < b & \"c\"\r\nline").EndElement()
            .StartElement("rect").EndElement()
            .StartElement("foreign", null).EndElement()
            .EndElement());

        Assert.AreEqual(direct, buffered);
        Assert.Contains("x=\"1.235\"", buffered);
        Assert.Contains("transform=\"matrix(1 0 0.5 1 12.345679 0)\"", buffered);
    }

    [TestMethod]
    [Requirement("FR-SVG-018")]
    public void Coordinates_AreFormattedWithTheDecimalsOfTheBuffer()
    {
        Assert.Contains("x=\"1\"", WriteBuffered(static b => b.StartElement("a").Attribute("x", 1.23456).EndElement(), decimals: 0));
        Assert.Contains("x=\"1.2346\"", WriteBuffered(static b => b.StartElement("a").Attribute("x", 1.23456).EndElement(), decimals: 4));
        Assert.Contains("x=\"1.23456\"", WriteBuffered(static b => b.StartElement("a").Attribute("x", 1.23456).EndElement(), decimals: 6));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgPageBuffer(7));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgPageBuffer(-1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgPageBuffer().StartElement("a").Attribute("x", double.NaN));
    }

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void InvalidCharacters_AreRemovedAtReplay_AndReportedOnceByTheWriter()
    {
        var sink = new CollectingDiagnosticsSink();

        string svg = WriteBuffered(static b => b.StartElement("text").Attribute("id", "a\u0000b").Text("x\u0001y").EndElement(), diagnostics: new DiagnosticsReporter(sink));

        XElement text = XDocument.Parse(svg).Root!.Elements().Single();
        Assert.AreEqual("xy", text.Value);
        Assert.AreEqual("ab", (string?)text.Attribute("id"));
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS2903", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void ReplayTwice_WritesTheSameContentTwice()
    {
        var buffer = new SvgPageBuffer();
        _ = buffer.StartElement("g").Attribute("id", "k").EndElement();

        string svg = WriteDirect(w =>
        {
            buffer.ReplayTo(w);
            buffer.ReplayTo(w);
        });

        Assert.Contains("<g id=\"k\" /><g id=\"k\" />", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void ReplayWithAnId_WritesItFirstOnTheRootElement()
    {
        var buffer = new SvgPageBuffer();
        _ = buffer.StartElement("mask").Attribute("x", 0d).StartElement("rect").Attribute("id", "inner").EndElement().EndElement();

        string svg = WriteDirect(w => buffer.ReplayTo(w, "mk7"));

        Assert.Contains("<mask id=\"mk7\" x=\"0\"><rect id=\"inner\" /></mask>", svg);
        Assert.IsTrue(buffer.RootHasAttribute("x"));
        Assert.IsFalse(buffer.RootHasAttribute("id"));
        Assert.IsFalse(buffer.RootHasAttribute("inner"));
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void ReplayWithAnId_NeedsASingleElement()
    {
        var two = new SvgPageBuffer();
        _ = two.StartElement("a").EndElement().StartElement("b").EndElement();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => WriteDirect(w => two.ReplayTo(w, "x")));
        Assert.IsFalse(two.IsSingleElement);
        Assert.IsFalse(new SvgPageBuffer().IsSingleElement);
        Assert.IsTrue(new SvgPageBuffer().StartElement("a").Text("t").EndElement().IsSingleElement);
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void ReplayOfAnOpenBuffer_IsRefused()
    {
        var open = new SvgPageBuffer();
        _ = open.StartElement("g");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => WriteDirect(w => open.ReplayTo(w)));
        Assert.AreEqual(1, open.Depth);
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void APrefixThatNoOpenElementDeclares_IsRefusedByTheWriterAtReplay()
    {
        var buffer = new SvgPageBuffer();
        _ = buffer.StartElement("image").Attribute("xlink:href", "x").EndElement();
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, writeDeclaration: false);
        _ = writer.StartElement("svg", SvgNamespace);

        _ = Assert.ThrowsExactly<ArgumentException>(() => buffer.ReplayTo(writer));
    }

    // ------------------------------------------------------------------ recording rules

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void Names_AreCheckedWhereTheyAreRecorded()
    {
        var buffer = new SvgPageBuffer();

        foreach (string bad in new[] { "", "1a", "a b", "a<b", "a:b:c", ":a", "a:", "a=b" })
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => buffer.StartElement(bad), bad);
        }

        _ = buffer.StartElement("g");
        foreach (string bad in new[] { "", "1a", "a b", "x\"y", "a:b:c" })
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => buffer.Attribute(bad, "v"), bad);
        }

        _ = Assert.ThrowsExactly<ArgumentException>(() => buffer.Attribute("xmlns", "http://www.w3.org/2000/svg"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => buffer.StartElement("p:q", SvgNamespace));
        _ = buffer.Attribute("xlink:href", "#a").Attribute("data-x", "1").Attribute("stroke-width", "1").Attribute("_a.b", "1");
        Assert.AreEqual(1, buffer.Depth, "Refused calls record nothing.");
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void AnAttribute_FollowsAStartTagDirectly()
    {
        var buffer = new SvgPageBuffer();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Attribute("a", "b"));
        _ = buffer.StartElement("g").Text("t");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Attribute("a", "b"));
        _ = buffer.EndElement();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Attribute("a", "b"));
        _ = buffer.StartElement("h").StartElement("i").EndElement();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Attribute("a", "b"));
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void EndElement_WithNothingOpen_IsRefused()
    {
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => new SvgPageBuffer().EndElement());
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void Seal_NeedsEveryElementClosed_AndEndsRecording()
    {
        var buffer = new SvgPageBuffer();
        _ = buffer.StartElement("g");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Seal());
        _ = buffer.EndElement().Seal();
        Assert.IsTrue(buffer.IsSealed);
        Assert.AreSame(buffer, buffer.Seal(), "Sealing twice is allowed.");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => buffer.StartElement("h"));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Text("t"));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => buffer.EndElement());
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Attribute("a", "b"));
    }

    [TestMethod]
    [Requirement("FR-SVG-013")]
    public void LengthAndOperationCount_MeasureThePageForTheOutputLimit()
    {
        var buffer = new SvgPageBuffer();
        _ = buffer.StartElement("rect").Attribute("x", 12.5).Text("abc").EndElement();

        // Operations: start, attribute, text, end. Characters: "rect" 4, "x" 1 + "12.5" 4, "abc" 3.
        Assert.AreEqual(4, buffer.OperationCount);
        Assert.AreEqual(12L, buffer.Length);
        Assert.AreEqual(0, buffer.Depth);
    }

    // ------------------------------------------------------------------ structural comparison

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void SealedBuffers_CompareByTheirOperations()
    {
        static SvgPageBuffer Make(string value, string tag = "g", int decimals = 3)
        {
            return new SvgPageBuffer(decimals).StartElement(tag).Attribute("a", value).Text("t").EndElement().Seal();
        }

        SvgPageBuffer one = Make("1");

        Assert.IsTrue(SvgPageBuffer.StructurallyEquals(one, Make("1")));
        Assert.AreEqual(one.GetStructuralHashCode(), Make("1").GetStructuralHashCode());
        Assert.IsTrue(SvgPageBuffer.StructurallyEquals(one, one));
        Assert.IsFalse(SvgPageBuffer.StructurallyEquals(one, Make("2")));
        Assert.IsFalse(SvgPageBuffer.StructurallyEquals(one, Make("1", tag: "h")));

        // A text is not an attribute value and an attribute is not a namespace: the kind of the operation counts.
        SvgPageBuffer text = new SvgPageBuffer().StartElement("g").Text("a").EndElement().Seal();
        SvgPageBuffer child = new SvgPageBuffer().StartElement("g").StartElement("a").EndElement().EndElement().Seal();
        Assert.IsFalse(SvgPageBuffer.StructurallyEquals(text, child));
        SvgPageBuffer withNamespace = new SvgPageBuffer().StartElement("g", SvgNamespace).EndElement().Seal();
        SvgPageBuffer without = new SvgPageBuffer().StartElement("g").EndElement().Seal();
        Assert.IsFalse(SvgPageBuffer.StructurallyEquals(withNamespace, without));
    }

    [TestMethod]
    [Requirement("FR-SVG-042")]
    public void AppendTo_RecordsTheCallsInsideTheOpenElementOfTheTarget()
    {
        // The content of a mask is written on its own and put inside the mask later; it writes the same bytes as when it is written there directly.
        var content = new SvgPageBuffer();
        _ = content.StartElement("rect").Attribute("x", 1d).EndElement().StartElement("g").Text("a").EndElement();
        var target = new SvgPageBuffer();
        _ = target.StartElement("mask").Attribute("id", "m");
        content.AppendTo(target);
        _ = target.EndElement();

        string appended = WriteDirect(writer => target.ReplayTo(writer));
        string direct = WriteBuffered(buffer => buffer.StartElement("mask").Attribute("id", "m").StartElement("rect").Attribute("x", 1d).EndElement().StartElement("g").Text("a").EndElement().EndElement());

        Assert.AreEqual(direct, appended);
        Assert.Contains("<mask id=\"m\"><rect x=\"1\" /><g>a</g></mask>", appended);
        Assert.AreEqual(6, content.OperationCount, "The source keeps its calls.");
    }

    [TestMethod]
    [Requirement("FR-SVG-042")]
    public void AppendTo_RefusesOpenElementsAndNull()
    {
        SvgPageBuffer open = new SvgPageBuffer().StartElement("g");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => open.AppendTo(new SvgPageBuffer()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgPageBuffer().AppendTo(null!));
    }

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void Comparison_NeedsSealedBuffers()
    {
        SvgPageBuffer sealedBuffer = new SvgPageBuffer().StartElement("g").EndElement().Seal();
        SvgPageBuffer open = new SvgPageBuffer().StartElement("g").EndElement();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => SvgPageBuffer.StructurallyEquals(sealedBuffer, open));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => open.GetStructuralHashCode());
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPageBuffer.StructurallyEquals(sealedBuffer, null!));
    }
}
