// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the XML writing conventions of the PPTX writer (<see cref="PptxXmlWriter"/> and <see cref="NamespaceOrder"/>, T21.02.01, FR-PPTX-060 to FR-PPTX-062). The
/// expected bytes are written out by hand from spec 21 sections 6.8 (the declaration, CR LF, the order of the namespace declarations) and from the value forms of
/// chapter 04 (integer EMU, 1/60,000 degrees, 1/100,000 percentages and percent strings in Strict, uppercase hex and braced GUIDs), not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PptxXmlWriterTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    // The largest ST_Coordinate, ECMA-376 Part 1 section 20.1.10.16.
    private const long MaxCoordinateEmu = 27_273_042_316_900;

    private static readonly string[] s_cultures = ["tr-TR", "ar-SA", "fa-IR", "de-DE", "hi-IN"];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string Prefixes(string rootPrefix, string rootNamespace, params string[] knownPrefixes)
    {
        var order = new NamespaceOrder(rootPrefix, rootNamespace);
        foreach (string prefix in knownPrefixes)
        {
            Assert.IsTrue(order.UseKnown(prefix));
        }

        return string.Join(' ', order.GetOrdered().Select(static pair => pair.Key));
    }

    // Writes a part: root p:sld with the namespaces given, then the body, and returns the bytes.
    private static byte[] Write(
        RecordingDiagnosticsSink sink,
        Action<PptxXmlWriter> body,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        NamespaceOrder? namespaces = null,
        PptxAttributeOrder? rootAttributes = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName, conformance))
        {
            NamespaceOrder order = namespaces ?? CreateSlideNamespaces();
            writer.StartRoot("sld", order, rootAttributes);
            body(writer);
            writer.EndElement();
            writer.Complete();
        }

        return stream.ToArray();
    }

    private static string WriteText(Action<PptxXmlWriter> body, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        return Encoding.UTF8.GetString(Write(new RecordingDiagnosticsSink(), body, conformance));
    }

    private static NamespaceOrder CreateSlideNamespaces()
    {
        var order = new NamespaceOrder("p", P);
        Assert.IsTrue(order.UseKnown("a"));
        Assert.IsTrue(order.UseKnown("r"));
        return order;
    }

    private const string SlideRoot = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\">";

    // ---- FR-PPTX-060: the bytes of a part ---------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PPTX-060")]
    public void Part_StartsWithDeclarationAndCrLf_WithoutBomAndWithoutIndentation()
    {
        byte[] bytes = Write(new RecordingDiagnosticsSink(), writer =>
        {
            writer.StartElement("p", "cSld");
            writer.StartElement("p", "spTree");
            writer.EndElement();
            writer.EndElement();
        });

        string expected = Declaration + SlideRoot + "<p:cSld><p:spTree /></p:cSld></p:sld>";
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(expected), bytes);

        // No byte order mark: the first byte is the "<" of the declaration. CR LF follows the declaration and appears nowhere else.
        Assert.AreEqual((byte)'<', bytes[0]);
        Assert.AreEqual(1, bytes.Count(static b => b == (byte)'\r'));
        Assert.AreEqual(1, bytes.Count(static b => b == (byte)'\n'));
    }

    [TestMethod]
    [Requirement("FR-PPTX-060")]
    public void Part_WritesNonAsciiTextAsUtf8()
    {
        byte[] bytes = Write(new RecordingDiagnosticsSink(), writer =>
        {
            writer.StartElement("a", "t");
            writer.WriteText("Gr\u00FC\u00DFe \u20AC \U0001F600");
            writer.EndElement();
        });

        // U+00FC = C3 BC, U+00DF = C3 9F, U+20AC = E2 82 AC, U+1F600 = F0 9F 98 80.
        byte[] encoded = [0x47, 0x72, 0xC3, 0xBC, 0xC3, 0x9F, 0x65, 0x20, 0xE2, 0x82, 0xAC, 0x20, 0xF0, 0x9F, 0x98, 0x80];
        string text = Encoding.UTF8.GetString(bytes);
        Assert.IsTrue(text.Contains("<a:t>Gr\u00FC\u00DFe \u20AC \U0001F600</a:t>", StringComparison.Ordinal));
        Assert.IsTrue(bytes.AsSpan().IndexOf(encoded) > 0);
    }

    [TestMethod]
    [Requirement("FR-PPTX-060")]
    public void Text_AndAttributes_AreEscapedAndLineBreaksInAttributesAreCharacterReferences()
    {
        string xml = WriteText(writer =>
        {
            writer.StartElement("a", "t", new PptxAttributeOrder("name"));
            writer.WriteAttribute("name", "x<y&\"z\"\r\n\t");
            writer.WriteText("a<b&c>d");
            writer.EndElement();
        });

        Assert.AreEqual(
            Declaration + SlideRoot + "<a:t name=\"x&lt;y&amp;&quot;z&quot;&#xD;&#xA;&#x9;\">a&lt;b&amp;c&gt;d</a:t></p:sld>",
            xml);
    }

    [TestMethod]
    [Requirement("FR-PPTX-060")]
    public void Part_IsTheSameInEveryCulture()
    {
        string Build()
        {
            return WriteText(writer =>
            {
                writer.StartElement("a", "off");
                writer.WriteCoordinate("x", new Length(-1_234_567), CoordinateType.Coordinate);
                writer.WriteInt32("n", 1_234_567);
                writer.WritePercentage("p", Ratio.FromPercent(12.5), PercentageType.Percentage);
                writer.EndElement();
            });
        }

        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string invariant = Build();
            foreach (string name in s_cultures)
            {
                CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo(name);
                Assert.AreEqual(invariant, Build(), name);
            }

            Assert.IsTrue(invariant.Contains("<a:off x=\"-1234567\" n=\"1234567\" p=\"12500\" />", StringComparison.Ordinal));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    [Requirement("FR-PPTX-060")]
    public void Writer_DoesNotCloseTheStream_AndUsesTheDeclarationOfTheSafeWriter()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            writer.StartRoot("presentation", new NamespaceOrder("p", P));
            writer.EndElement();
            writer.Complete();
        }

        Assert.IsTrue(stream.CanWrite);
        Assert.AreEqual(Declaration + "<p:presentation xmlns:p=\"" + P + "\" />", Encoding.UTF8.GetString(stream.ToArray()));
    }

    // ---- FR-PPTX-061: the namespace declarations --------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void FixedOrder_IsTheListOfSection68()
    {
        string[] expected = ["mc", "p14", "p15", "p188", "a14", "a16", "adec", "ahyp", "asvg", "thm15", "m", "c", "dgm", "pic"];
        CollectionAssert.AreEqual(expected, NamespaceOrder.FixedOrder.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void Declarations_AreOrderedWhateverTheOrderOfTheCalls()
    {
        // Every known prefix, asked for in reverse; the result is the root's, then a, r, then the list of section 6.8.
        string[] everyKnown = NamespaceOrder.FixedOrder.Concat(["r", "a"]).Reverse().ToArray();
        Assert.AreEqual("p a r mc p14 p15 p188 a14 a16 adec ahyp asvg thm15 m c dgm pic", Prefixes("p", P, everyKnown));
        Assert.AreEqual("p a r mc p14 p15 p188 a14 a16 adec ahyp asvg thm15 m c dgm pic", Prefixes("p", P, everyKnown.Reverse().ToArray()));
    }

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void Declarations_OfTheWholeRootAreWrittenAsAttributesInOrder()
    {
        var order = new NamespaceOrder("p", P);
        Assert.IsTrue(order.UseKnown("p14"));
        Assert.IsTrue(order.UseKnown("mc"));
        Assert.IsTrue(order.UseKnown("r"));
        Assert.IsTrue(order.UseKnown("a"));
        Assert.IsTrue(order.UseKnown("pic"));
        string xml = Encoding.UTF8.GetString(Write(new RecordingDiagnosticsSink(), static _ => { }, namespaces: order));

        Assert.AreEqual(
            Declaration + "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\""
            + " xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\""
            + " xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\""
            + " xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\" />",
            xml);
    }

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void Declarations_OfARootThatIsInTheDrawingMlNamespace_PutItFirst()
    {
        // a:theme: its own namespace is "a", so r follows, then the others.
        Assert.AreEqual("a r thm15", Prefixes("a", A, "thm15", "r"));

        // A chart root: its own namespace first although "c" is late in the fixed order.
        Assert.AreEqual("c a r", Prefixes("c", "http://schemas.openxmlformats.org/drawingml/2006/chart", "r", "a"));
    }

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void Declarations_OnlyForNamespacesThatAreUsed()
    {
        var order = new NamespaceOrder("p", P);
        Assert.AreEqual(1, order.Count);
        Assert.IsFalse(order.Contains("a"));
        Assert.IsTrue(order.UseKnown("a"));
        Assert.IsTrue(order.UseKnown("a"));
        Assert.AreEqual(2, order.Count);
        Assert.IsTrue(order.Contains("a"));
        Assert.IsFalse(order.Contains("r"));
    }

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void PreservedNamespaces_KeepTheirPrefixAndFollowInFirstSeenOrder()
    {
        var order = new NamespaceOrder("p", P);
        Assert.IsTrue(order.Use("zz", "urn:example:z"));
        Assert.IsTrue(order.UseKnown("pic"));
        Assert.IsTrue(order.Use("aa", "urn:example:a"));
        Assert.IsTrue(order.UseKnown("r"));
        Assert.IsTrue(order.Use("zz", "urn:example:z"));

        // zz was seen before aa, so it stays before it (no alphabetical order for the others), after every known prefix.
        Assert.AreEqual(
            "p r pic zz aa",
            string.Join(' ', order.GetOrdered().Select(static pair => pair.Key)));
        Assert.AreEqual("urn:example:z", order.GetOrdered()[3].Value);
    }

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void PreservedPayload_WithAKnownPrefixForAnotherNamespace_IsNotKnown()
    {
        var order = new NamespaceOrder("p", P);
        Assert.IsTrue(order.Use("custom", "urn:example:custom"));

        // "mc" bound by a payload to another namespace counts as a payload namespace: it takes its first-seen place after "custom".
        Assert.IsTrue(order.Use("mc", "urn:example:not-mce"));
        Assert.IsTrue(order.UseKnown("a"));
        Assert.AreEqual("p a custom mc", string.Join(' ', order.GetOrdered().Select(static pair => pair.Key)));
    }

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void PrefixBoundToAnotherNamespace_IsRefusedSoThePayloadDeclaresItItself()
    {
        var order = new NamespaceOrder("p", P);
        Assert.IsTrue(order.UseKnown("a"));
        Assert.IsFalse(order.Use("a", "urn:example:other-a"));
        Assert.IsFalse(order.Use("p", "urn:example:other-p"));
        Assert.IsTrue(order.Use("a", A));
        Assert.AreEqual(2, order.Count);
        Assert.AreEqual(A, order.GetOrdered()[1].Value);
    }

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void NamespaceOrder_RejectsWhatCannotBeDeclared()
    {
        var order = new NamespaceOrder("p", P);
        Assert.ThrowsExactly<ArgumentException>(() => order.UseKnown("nosuch"));
        Assert.ThrowsExactly<ArgumentException>(() => order.Use("1bad", "urn:x"));
        Assert.ThrowsExactly<ArgumentException>(() => order.Use("x", string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => order.Use(null!, "urn:x"));

        // The xml prefix is bound by XML itself: it is accepted and never written.
        Assert.IsTrue(order.Use("xml", "http://www.w3.org/XML/1998/namespace"));
        Assert.AreEqual(1, order.Count);
    }

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void ChildElements_UseThePrefixesOfTheRoot_WithoutRepeatingTheDeclaration()
    {
        string xml = WriteText(writer =>
        {
            writer.StartElement("p", "cSld");
            writer.StartElement("a", "off");
            writer.WriteAttribute("r:embed", "rId2");
            writer.EndElement();
            writer.EndElement();
        });

        Assert.AreEqual(Declaration + SlideRoot + "<p:cSld><a:off r:embed=\"rId2\" /></p:cSld></p:sld>", xml);
    }

    // ---- FR-PPTX-062: schema order and chapter 04 values ------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PPTX-061")]
    public void Element_WithAPrefixTheRootDoesNotDeclare_IsRefused()
    {
        // Only namespaces that were registered are declared, and every namespace is declared on the root: an element cannot bring its own.
        Assert.ThrowsExactly<ArgumentException>(() => WriteText(writer => writer.StartElement("p14", "creationId")));
    }

    [TestMethod]
    [Requirement("FR-PPTX-062")]
    public void Attributes_AreWrittenInTheOrderOfTheSchema_AndTheOmittedOnesAreSkipped()
    {
        // CT_Picture-like order: id, name, r:embed, descr, hidden. The caller leaves out descr.
        var order = new PptxAttributeOrder("id", "name", "r:embed", "descr", "hidden");
        string xml = WriteText(writer =>
        {
            writer.StartElement("p", "cNvPr", order);
            writer.WriteInt32("id", 4);
            writer.WriteAttribute("name", "Picture 3");
            writer.WriteAttribute("r:embed", "rId5");
            writer.WriteBoolean("hidden", true);
            writer.EndElement();
        });

        Assert.AreEqual(Declaration + SlideRoot + "<p:cNvPr id=\"4\" name=\"Picture 3\" r:embed=\"rId5\" hidden=\"1\" /></p:sld>", xml);
    }

    [TestMethod]
    [Requirement("FR-PPTX-062")]
    public void Attributes_OutOfSchemaOrderOrRepeatedOrUnknown_AreRefused()
    {
        var order = new PptxAttributeOrder("x", "y", "z");
        Assert.ThrowsExactly<InvalidOperationException>(() => WriteText(writer =>
        {
            writer.StartElement("a", "off", order);
            writer.WriteInt32("y", 1);
            writer.WriteInt32("x", 2);
        }));
        Assert.ThrowsExactly<InvalidOperationException>(() => WriteText(writer =>
        {
            writer.StartElement("a", "off", order);
            writer.WriteInt32("x", 1);
            writer.WriteInt32("x", 2);
        }));
        Assert.ThrowsExactly<ArgumentException>(() => WriteText(writer =>
        {
            writer.StartElement("a", "off", order);
            writer.WriteInt32("w", 1);
        }));

        // An attribute that is left out for its default still counts as passed.
        Assert.ThrowsExactly<InvalidOperationException>(() => WriteText(writer =>
        {
            writer.StartElement("a", "off", order);
            writer.WriteInt32("y", 0, omitWhen: 0);
            writer.WriteInt32("x", 1);
        }));
        Assert.ThrowsExactly<ArgumentException>(() => _ = new PptxAttributeOrder("a", "a"));
    }

    [TestMethod]
    [Requirement("FR-PPTX-062")]
    public void Attribute_AfterChildOrTextOrEndOfElement_IsRefused()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => WriteText(writer =>
        {
            writer.StartElement("p", "cSld");
            writer.StartElement("p", "spTree");
            writer.EndElement();
            writer.WriteAttribute("name", "late");
        }));
        Assert.ThrowsExactly<InvalidOperationException>(() => WriteText(writer =>
        {
            writer.StartElement("a", "t");
            writer.WriteText("text");
            writer.WriteAttribute("name", "late");
        }));
    }

    [TestMethod]
    [Requirement("FR-PPTX-062")]
    public void OmitWhen_LeavesOutAttributesThatHoldTheirDefault()
    {
        string xml = WriteText(writer =>
        {
            writer.StartElement("a", "bodyPr");
            writer.WriteAttribute("anchor", "t", omitWhen: "t");
            writer.WriteAttribute("wrap", "none", omitWhen: "square");
            writer.WriteBoolean("fromWordArt", false, omitWhen: false);
            writer.WriteBoolean("rtlCol", true, omitWhen: false);
            writer.WriteInt32("numCol", 1, omitWhen: 1);
            writer.WriteInt64("big", 5_000_000_000, omitWhen: 0);
            writer.WriteCoordinate("lIns", new Length(91_440), CoordinateType.Coordinate32, omitWhen: new Length(91_440));
            writer.WriteAngle("rot", Angle.Zero, AngleType.Angle, omitWhen: Angle.Zero);
            writer.WritePercentage("spcFirstLastPara", Ratio.One, PercentageType.Percentage, omitWhen: Ratio.One);
            writer.EndElement();
        });

        Assert.AreEqual(Declaration + SlideRoot + "<a:bodyPr wrap=\"none\" rtlCol=\"1\" big=\"5000000000\" /></p:sld>", xml);
    }

    [TestMethod]
    [Requirement("FR-PPTX-062")]
    public void Values_AreFormattedWithTheChapter04Codecs_ForTransitional()
    {
        string xml = WriteText(writer =>
        {
            writer.StartElement("a", "x");
            writer.WriteBoolean("t", true);
            writer.WriteBoolean("f", false);
            writer.WriteInt32("min", int.MinValue);
            writer.WriteInt64("max", long.MaxValue);
            writer.WriteCoordinate("emu", new Length(914_400), CoordinateType.Coordinate);
            writer.WriteCoordinate("neg", new Length(-12_700), CoordinateType.Coordinate);
            writer.WriteAngle("rot", Angle.FromDegrees(90), AngleType.Angle);
            writer.WriteAngle("neg2", new Angle(-60_000), AngleType.PositiveFixedAngle);
            writer.WritePercentage("alpha", Ratio.FromPercent(50), PercentageType.PositiveFixedPercentage);
            writer.WritePercentage("frac", Ratio.FromPercent(12.5), PercentageType.Percentage);
            writer.WriteHexColor("val", new Rgb24(0x1F, 0x2E, 0xAB));
            writer.WriteGuid("id", new Guid("0a1b2c3d-4e5f-6071-8293-a4b5c6d7e8f9"));
            writer.EndElement();
        });

        // 90 degrees = 5,400,000; -1 degree as ST_PositiveFixedAngle is 359 degrees = 21,540,000; 12.5% = 12,500 of 1/100,000.
        Assert.AreEqual(
            Declaration + SlideRoot
            + "<a:x t=\"1\" f=\"0\" min=\"-2147483648\" max=\"9223372036854775807\" emu=\"914400\" neg=\"-12700\" rot=\"5400000\" neg2=\"21540000\""
            + " alpha=\"50000\" frac=\"12500\" val=\"1F2EAB\" id=\"{0A1B2C3D-4E5F-6071-8293-A4B5C6D7E8F9}\" /></p:sld>",
            xml);
    }

    [TestMethod]
    [Requirement("FR-PPTX-062")]
    public void Percentages_AreIntegersInTransitionalAndInTheFirstEdition_AndPercentStringsInStrict()
    {
        Action<PptxXmlWriter> body = static writer =>
        {
            writer.StartElement("a", "x");
            writer.WritePercentage("half", Ratio.FromPercent(50), PercentageType.Percentage);
            writer.WritePercentage("frac", Ratio.FromPercent(12.5), PercentageType.Percentage);
            writer.WritePercentage("zero", Ratio.Zero, PercentageType.Percentage);
            writer.EndElement();
        };

        const string Integers = "<a:x half=\"50000\" frac=\"12500\" zero=\"0\" /></p:sld>";
        Assert.AreEqual(Declaration + SlideRoot + Integers, WriteText(body, OoxmlConformance.Transitional));
        Assert.AreEqual(Declaration + SlideRoot + Integers, WriteText(body, OoxmlConformance.Ecma376First));
        Assert.AreEqual(Declaration + SlideRoot + "<a:x half=\"50%\" frac=\"12.5%\" zero=\"0%\" /></p:sld>", WriteText(body, OoxmlConformance.Strict));
    }

    [TestMethod]
    [Requirement("FR-PPTX-062")]
    public void Syntax_FollowsTheConformanceClass_AndAsLoadedIsRefused()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var strict = new PptxXmlWriter(stream, scope, PartName, OoxmlConformance.Strict))
        {
            Assert.AreEqual(OoxmlValueSyntax.Strict, strict.Syntax);
            Assert.AreEqual(OoxmlConformance.Strict, strict.Conformance);
        }

        using (var first = new PptxXmlWriter(new MemoryStream(), scope, PartName, OoxmlConformance.Ecma376First))
        {
            Assert.AreEqual(OoxmlValueSyntax.Transitional, first.Syntax);
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PptxXmlWriter(new MemoryStream(), scope, PartName, OoxmlConformance.AsLoaded));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PptxXmlWriter(new MemoryStream(), scope, PartName, (OoxmlConformance)99));
    }

    [TestMethod]
    [Requirement("FR-PPTX-062")]
    [Requirement("SR-CORE-026")]
    public void OutOfRangeValues_AreClamped_AndReportedOncePerPartAndElement()
    {
        var sink = new RecordingDiagnosticsSink();
        byte[] bytes = Write(sink, writer =>
        {
            writer.StartElement("a", "off");
            writer.WriteCoordinate("x", new Length(MaxCoordinateEmu + 1), CoordinateType.Coordinate);
            writer.WriteCoordinate("y", new Length(MaxCoordinateEmu + 2), CoordinateType.Coordinate);
            writer.EndElement();
            writer.StartElement("a", "ext");
            writer.WriteCoordinate("cx", new Length(-5), CoordinateType.PositiveCoordinate);
            writer.WriteAngle("rot", new Angle(21_600_000), AngleType.PositiveFixedAngle);
            writer.WritePercentage("val", new Ratio(150_000), PercentageType.PositiveFixedPercentage);
            writer.EndElement();
        });

        string xml = Encoding.UTF8.GetString(bytes);
        Assert.IsTrue(xml.Contains("<a:off x=\"27273042316900\" y=\"27273042316900\" />", StringComparison.Ordinal), xml);
        Assert.IsTrue(xml.Contains("<a:ext cx=\"0\" rot=\"0\" val=\"100000\" />", StringComparison.Ordinal), xml);

        // Two elements, one diagnostic each: the first attribute that was clamped names the location.
        Assert.AreEqual(2, sink.Count);
        sink.AssertCount("PS0420", 2);
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics[0].Severity);
        Assert.AreEqual(PartName, sink.Diagnostics[0].Location?.PartName);
        Assert.AreEqual("p:sld/a:off/@x", sink.Diagnostics[0].Location?.XmlPath);
        Assert.AreEqual("p:sld/a:ext/@cx", sink.Diagnostics[1].Location?.XmlPath);
    }

    [TestMethod]
    [Requirement("FR-PPTX-062")]
    public void ValuesInRange_ReportNothing()
    {
        var sink = new RecordingDiagnosticsSink();
        _ = Write(sink, writer =>
        {
            writer.StartElement("a", "off");
            writer.WriteCoordinate("x", new Length(MaxCoordinateEmu), CoordinateType.Coordinate);
            writer.WriteAngle("rot", new Angle(21_599_999), AngleType.PositiveFixedAngle);
            writer.WritePercentage("val", Ratio.One, PercentageType.PositiveFixedPercentage);
            writer.EndElement();
        });

        sink.AssertNone();
    }

    // ---- the state of the writer ------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PPTX-060")]
    public void Writer_RefusesWhatBreaksTheStructure()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using var writer = new PptxXmlWriter(stream, scope, PartName);

        Assert.ThrowsExactly<InvalidOperationException>(() => writer.StartElement("p", "cSld"));
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.EndElement());
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.Complete());
        writer.StartRoot("sld", CreateSlideNamespaces());
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.StartRoot("sld", CreateSlideNamespaces()));
        Assert.AreEqual(1, writer.Depth);
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.Complete());
        writer.EndElement();
        writer.Complete();
        Assert.AreEqual(0, writer.Depth);
    }

    [TestMethod]
    [Requirement("FR-PPTX-060")]
    public void Writer_RefusesNullArguments_AndAStreamThatCannotBeWritten()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new PptxXmlWriter(null!, scope, PartName));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new PptxXmlWriter(new MemoryStream(), null!, PartName));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new PptxXmlWriter(new MemoryStream(), scope, null!));
        Assert.ThrowsExactly<ArgumentException>(() => _ = new PptxXmlWriter(new MemoryStream(new byte[1], writable: false), scope, PartName));
    }

    [TestMethod]
    [Requirement("FR-PPTX-060")]
    public void Writer_AfterDispose_RefusesFurtherWork()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var writer = new PptxXmlWriter(new MemoryStream(), scope, PartName);
        writer.Dispose();
        writer.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => writer.StartRoot("sld", CreateSlideNamespaces()));
    }

    [TestMethod]
    [Requirement("FR-PPTX-060")]
    public void Output_IsIdenticalOnRepeatedRuns()
    {
        Action<PptxXmlWriter> body = static writer =>
        {
            writer.StartElement("p", "cSld");
            writer.StartElement("a", "off");
            writer.WriteCoordinate("x", new Length(100), CoordinateType.Coordinate);
            writer.EndElement();
            writer.EndElement();
        };

        CollectionAssert.AreEqual(
            Write(new RecordingDiagnosticsSink(), body),
            Write(new RecordingDiagnosticsSink(), body));
    }
}
