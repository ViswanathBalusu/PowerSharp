// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Drawing;

/// <summary>
/// Tests of the opaque content of a color element on the write side (<see cref="DrawingColorWriter"/>, T04.08.03, SR-CORE-010, SR-CORE-021, FR-CORE-136): the documents of
/// <c>OpaqueColorContentTests</c> (T04.07.03) are read and written again, and the color element that comes out is compared with the one that went in by what XML says it is
/// (names and namespaces, attribute values, children, text and comments), which does not depend on the prefixes, the order of the attributes or the namespace declarations that
/// a writer puts where it likes; chapter 36 has no semantic diff yet, so the comparison is the small canonical form of this file. The exact text is checked for specs built by
/// hand, where the expected output is written out from the rules of the spec: a child before the transform at its index, attributes after the ones the writer writes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CORE-010")]
[Requirement("SR-CORE-021")]
[Requirement("FR-CORE-136")]
public sealed class OpaqueColorRoundTripTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string Ext = "urn:example:ext";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static readonly string[] s_orderOfFive = ["first", "second", "tint", "third", "shade", "fourth", "fifth"];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string Namespace(OoxmlConformance conformance)
    {
        return conformance == OoxmlConformance.Strict ? AStrict : A;
    }

    // Reads the color of <a:root><a:solidFill>COLOR</a:solidFill></a:root>, where the root declares a and x and nothing else.
    private static ColorSpec Read(string color, ConformanceClass conformance = ConformanceClass.Transitional)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope, conformance: conformance);
        string ns = conformance == ConformanceClass.Strict ? AStrict : A;
        string xml = "<a:root xmlns:a=\"" + ns + "\" xmlns:x=\"" + Ext + "\"><a:solidFill>" + color + "</a:solidFill></a:root>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        _ = reader.Read();
        do
        {
            _ = reader.Read();
        }
        while (reader.NodeType != XmlNodeType.Element);

        ColorSpec? spec = DrawingColorReader.ReadChoice(reader, new PptxValueReader(context, reader));
        Assert.IsNotNull(spec);
        return spec;
    }

    // Writes <a:root><a:solidFill>COLOR</a:solidFill></a:root>, the root declaring x as well when asked, and returns the whole text; nothing is reported by the writer.
    private static string Write(ColorSpec spec, OoxmlConformance conformance = OoxmlConformance.Transitional, bool declareExtension = true)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart, conformance))
        {
            var namespaces = new NamespaceOrder("a", Namespace(conformance));
            if (declareExtension)
            {
                _ = namespaces.Use("x", Ext);
            }

            writer.StartRoot("root", namespaces);
            writer.StartElement("a", "solidFill");
            DrawingColorWriter.WriteChoice(writer, spec, "a", addMissingLastColor: false);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        sink.AssertNone();
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // The color element of the part text, as the canonical form of what it says.
    private static string CanonicalColor(string part)
    {
        XElement color = XDocument.Parse(part).Root!.Elements().Single().Elements().Single();
        var text = new StringBuilder();
        AppendCanonical(text, color);
        return text.ToString();
    }

    private static string CanonicalOfColorXml(string color, string ns)
    {
        return CanonicalColor("<a:root xmlns:a=\"" + ns + "\" xmlns:x=\"" + Ext + "\"><a:solidFill>" + color + "</a:solidFill></a:root>");
    }

    // {namespace}name[attr=value,...](children); attributes sorted by expanded name, namespace declarations left out, comments and text kept.
    private static void AppendCanonical(StringBuilder text, XNode node)
    {
        switch (node)
        {
            case XElement element:
                _ = text.Append('<').Append(element.Name.ToString());
                foreach (XAttribute attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration).OrderBy(a => a.Name.ToString(), StringComparer.Ordinal))
                {
                    _ = text.Append(' ').Append(attribute.Name.ToString()).Append('=').Append(attribute.Value).Append(';');
                }

                _ = text.Append('>');
                foreach (XNode child in element.Nodes())
                {
                    AppendCanonical(text, child);
                }

                _ = text.Append("</>");
                break;
            case XText content:
                _ = text.Append('"').Append(content.Value).Append('"');
                break;
            case XComment comment:
                _ = text.Append("<!--").Append(comment.Value).Append("-->");
                break;
            default:
                _ = text.Append(node.NodeType);
                break;
        }
    }

    // Reads a color, writes it and checks that the element has the same meaning as the one that was read.
    private static string AssertRoundTrip(string color, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        ColorSpec spec = Read(color, conformance == OoxmlConformance.Strict ? ConformanceClass.Strict : ConformanceClass.Transitional);
        string written = Write(spec, conformance);
        Assert.AreEqual(CanonicalOfColorXml(color, Namespace(conformance)), CanonicalColor(written), written);
        return written;
    }

    private static string Red(string content)
    {
        return "<a:srgbClr val=\"FF0000\">" + content + "</a:srgbClr>";
    }

    // ---- children ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ExtensionChildBetweenTwoTransforms_IsWrittenBetweenThem()
    {
        string written = AssertRoundTrip(Red("<a:lumMod val=\"75000\"/><x:ext uri=\"u1\"><x:inner flag=\"1\">text</x:inner><!-- note --></x:ext><a:lumOff val=\"25000\"/>"));

        // The order of the elements is that of the document: lumMod, ext, lumOff.
        XElement color = XDocument.Parse(written).Root!.Elements().Single().Elements().Single();
        CollectionAssert.AreEqual(new[] { XName.Get("lumMod", A), XName.Get("ext", Ext), XName.Get("lumOff", A) }, color.Elements().Select(e => e.Name).ToArray());
    }

    [TestMethod]
    public void UnknownChildren_AreWrittenAtTheNumberOfTransformsBeforeThem()
    {
        string written = AssertRoundTrip(Red("<x:first/><x:second/><a:tint val=\"1000\"/><x:third/><a:shade val=\"2000\"/><x:fourth/><x:fifth/>"));
        XElement color = XDocument.Parse(written).Root!.Elements().Single().Elements().Single();
        CollectionAssert.AreEqual(
            s_orderOfFive,
            color.Elements().Select(e => e.Name.LocalName).ToArray());
    }

    [TestMethod]
    public void ChildThatIsNotATransform_InTheDrawingMlNamespace_IsWrittenInPlace()
    {
        _ = AssertRoundTrip(Red(
            "<a:tint val=\"1000\"/><a:LumMod val=\"6\"/><a:extLst><a:ext uri=\"u\"><a:lumMod val=\"7\"/></a:ext></a:extLst><a:shade val=\"2000\"/>"));
    }

    [TestMethod]
    public void ColorWithOnlyUnknownChildren_WritesThemInOrder()
    {
        _ = AssertRoundTrip(Red("<x:one/><x:two a=\"1\"/>"));
    }

    [TestMethod]
    public void UnknownChildAfterTheLastTransform_IsWrittenLast()
    {
        string written = AssertRoundTrip(Red("<a:alpha val=\"50000\"/><a:gray/><x:tail/>"));
        XElement color = XDocument.Parse(written).Root!.Elements().Single().Elements().Single();
        Assert.AreEqual("tail", color.Elements().Last().Name.LocalName);
    }

    [TestMethod]
    public void UnknownChildWithTextEntitiesAndEmptyElements_AreWrittenAsRead()
    {
        _ = AssertRoundTrip(Red("<x:a b=\"1 &amp; 2\">t&lt;u</x:a><x:empty/>"));
    }

    [TestMethod]
    public void NamespaceDeclaredOnlyOnTheRoot_IsDeclaredByTheChildThatUsesIt()
    {
        // The part that is written declares neither a nor x on the color, and the written child is parsed on its own by this test only through its own declarations.
        ColorSpec spec = Read(Red("<x:wrap><a:extLst x:note=\"n\"><a:ext uri=\"u\"/></a:extLst></x:wrap>"));
        string written = Write(spec, declareExtension: false);
        XElement wrap = XDocument.Parse(written).Root!.Elements().Single().Elements().Single().Elements().Single();
        Assert.AreEqual(XName.Get("wrap", Ext), wrap.Name);
        Assert.AreEqual("n", (string?)wrap.Element(XName.Get("extLst", A))!.Attribute(XName.Get("note", Ext)));
        Assert.IsTrue(written.Contains("xmlns:x=\"" + Ext + "\"", StringComparison.Ordinal), written);
    }

    [TestMethod]
    public void InvalidTransform_StaysWhereItWasAndItsAttributesWithIt()
    {
        // lumMod val="bad" is an opaque child at index 1 (with its own attribute q); the tint after it is the second transform and keeps its attribute r at index 1.
        _ = AssertRoundTrip(Red("<a:alpha val=\"1000\"/><x:ext/><a:lumMod val=\"bad\" q=\"1\"/><a:tint val=\"2000\" r=\"2\"/>"));
    }

    [TestMethod]
    public void ManyUnknownChildren_AreWrittenInOrderAtTheirIndexes()
    {
        var xml = new StringBuilder();
        for (int i = 0; i < 300; i++)
        {
            _ = xml.Append("<x:c n=\"").Append(i).Append("\"/>");
            if (i % 100 == 99)
            {
                _ = xml.Append("<a:alpha val=\"1000\"/>");
            }
        }

        string written = AssertRoundTrip(Red(xml.ToString()));
        XElement color = XDocument.Parse(written).Root!.Elements().Single().Elements().Single();
        Assert.AreEqual(303, color.Elements().Count());
        Assert.AreEqual("alpha", color.Elements().ElementAt(100).Name.LocalName);
        Assert.AreEqual("alpha", color.Elements().ElementAt(201).Name.LocalName);
        Assert.AreEqual("alpha", color.Elements().ElementAt(302).Name.LocalName);
    }

    // ---- attributes -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void UnknownAttributesOnTransforms_AreWrittenOnTheirOwnElement()
    {
        string written = AssertRoundTrip(Red("<a:tint val=\"1000\"/><a:lumMod val=\"75000\" note=\"keep\" x:flag=\"1\"/><a:lumOff val=\"2000\"/>"));
        XElement color = XDocument.Parse(written).Root!.Elements().Single().Elements().Single();
        Assert.AreEqual(0, color.Elements().ElementAt(0).Attributes().Count(a => a.Name != "val"));
        XElement lumMod = color.Elements().ElementAt(1);
        Assert.AreEqual("keep", (string?)lumMod.Attribute("note"));
        Assert.AreEqual("1", (string?)lumMod.Attribute(XName.Get("flag", Ext)));
        Assert.AreEqual(0, color.Elements().ElementAt(2).Attributes().Count(a => a.Name != "val"));
    }

    [TestMethod]
    public void UnknownAttributes_OnSeveralTransforms_KeepTheirOwnElements()
    {
        _ = AssertRoundTrip(Red("<a:alpha val=\"1000\" a1=\"x\"/><a:alpha val=\"2000\"/><a:alpha val=\"3000\" a3=\"y\" a3b=\"z\"/>"));
    }

    [TestMethod]
    [DataRow("comp")]
    [DataRow("inv")]
    [DataRow("gray")]
    [DataRow("gamma")]
    [DataRow("invGamma")]
    public void TransformWithoutAValue_WritesEveryAttributeItHad_ValIncluded(string element)
    {
        // SR-CORE-021: the element has no val in the schema, and the reader kept the one this file has.
        string written = AssertRoundTrip(Red("<a:tint val=\"1000\"/><a:" + element + " val=\"123\" other=\"o\"/>"));
        XElement color = XDocument.Parse(written).Root!.Elements().Single().Elements().Single();
        XElement transform = color.Elements().Last();
        Assert.AreEqual("123", (string?)transform.Attribute("val"));
        Assert.AreEqual("o", (string?)transform.Attribute("other"));
    }

    [TestMethod]
    public void AttributeInAnotherNamespace_NamedLikeAReadAttribute_AndXmlLang_AreWritten()
    {
        string written = AssertRoundTrip(Red("<a:alpha val=\"1000\" x:val=\"2\" xml:lang=\"en\"/>"));
        XElement alpha = XDocument.Parse(written).Root!.Elements().Single().Elements().Single().Elements().Single();
        Assert.AreEqual("1000", (string?)alpha.Attribute("val"));
        Assert.AreEqual("2", (string?)alpha.Attribute(XName.Get("val", Ext)));
        Assert.AreEqual("en", (string?)alpha.Attribute(XNamespace.Xml + "lang"));
        Assert.IsTrue(written.Contains("xml:lang=\"en\"", StringComparison.Ordinal), written);
    }

    [TestMethod]
    [DataRow("<a:srgbClr val=\"336699\" extra=\"1\" x:flag=\"yes\"><a:tint val=\"1000\"/></a:srgbClr>")]
    [DataRow("<a:srgbClr val=\"336699\" extra=\"1\"/>")]
    [DataRow("<a:srgbClr val=\"336699\" lastClr=\"000000\" r=\"1\"/>")]
    [DataRow("<a:scrgbClr r=\"1000\" g=\"2000\" b=\"3000\" val=\"1\" q=\"2\"><a:alpha val=\"5\"/></a:scrgbClr>")]
    [DataRow("<a:hslClr hue=\"600000\" sat=\"50000\" lum=\"50000\" lastClr=\"000000\"/>")]
    [DataRow("<a:sysClr val=\"windowText\" lastClr=\"000000\" other=\"o\"/>")]
    [DataRow("<a:schemeClr val=\"accent1\" extra=\"1\"/>")]
    [DataRow("<a:schemeClr val=\"accent1\" lastClr=\"000000\"><a:lumMod val=\"50000\"/></a:schemeClr>")]
    [DataRow("<a:prstClr val=\"red\" hue=\"1\"/>")]
    public void UnknownAttributesOnTheColorElement_AreWrittenOnTheColorElementOfEachModel(string color)
    {
        _ = AssertRoundTrip(color);
    }

    [TestMethod]
    public void EverythingTogether_IsWrittenBack()
    {
        _ = AssertRoundTrip(
            "<a:schemeClr val=\"accent2\" extra=\"e\" x:q=\"1\"><x:head/><a:lumMod val=\"60000\" m=\"1\"/><x:mid a=\"b\"><x:deep/></x:mid><a:lumOff val=\"40000\"/><a:alpha val=\"50000\" x:z=\"2\"/><x:tail/></a:schemeClr>");
    }

    [TestMethod]
    public void Strict_RoundTripKeepsOpaqueContent_AndWritesThePercentStringsOfStrict()
    {
        const string Color = "<a:srgbClr val=\"FF0000\" extra=\"1\"><a:lumMod val=\"75%\" n=\"1\"/><x:ext uri=\"u\"/><a:lumOff val=\"25%\"/></a:srgbClr>";
        string written = AssertRoundTrip(Color, OoxmlConformance.Strict);
        Assert.IsTrue(written.Contains("<a:lumMod val=\"75%\" n=\"1\" />", StringComparison.Ordinal), written);
    }

    // ---- reading the output again -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void WrittenColor_ReadsBackWithTheSameTransformsChildrenAndAttributes()
    {
        ColorSpec first = Read(Red("<x:a/><a:tint val=\"1000\" t=\"1\"/><x:b k=\"v\"/><a:shade val=\"2000\"/><x:c/>"));
        string written = Write(first);

        ColorSpec second = Read(XDocument.Parse(written).Root!.Elements().Single().Elements().Single().ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        CollectionAssert.AreEqual(first.Transforms.ToArray(), second.Transforms.ToArray());
        CollectionAssert.AreEqual(first.OpaqueAttributes.ToArray(), second.OpaqueAttributes.ToArray());
        CollectionAssert.AreEqual(first.OpaqueChildren.Select(c => c.Index).ToArray(), second.OpaqueChildren.Select(c => c.Index).ToArray());
        CollectionAssert.AreEqual(
            first.OpaqueChildren.Select(c => XElement.Parse(c.Xml).Name).ToArray(),
            second.OpaqueChildren.Select(c => XElement.Parse(c.Xml).Name).ToArray());
    }

    // ---- exact text for specs built by hand -------------------------------------------------------------------------------------------

    [TestMethod]
    public void ChildAtIndexOne_AndAttributesOnTheColorAndTheTransforms_AreWrittenInPlace()
    {
        ColorSpec spec = ColorSpec.FromHex("FF0000")
            .WithTransforms([new ColorTransform(ColorTransformKind.LuminanceModulation, 75_000), new ColorTransform(ColorTransformKind.LuminanceOffset, 25_000)])
            .WithOpaqueChildren([new OpaqueChild(1, "<x:e xmlns:x=\"" + Ext + "\" k=\"v\"/>")])
            .WithOpaqueAttributes(
            [
                new OpaqueAttribute(OpaqueAttribute.OnColorElement, null, "extra", "1"),
                new OpaqueAttribute(1, Ext, "flag", "y"),
                new OpaqueAttribute(0, null, "note", "n"),
            ]);

        string expected = Declaration
            + "<a:root xmlns:a=\"" + A + "\" xmlns:x=\"" + Ext + "\"><a:solidFill>"
            + "<a:srgbClr val=\"FF0000\" extra=\"1\">"
            + "<a:lumMod val=\"75000\" note=\"n\" />"
            + "<x:e xmlns:x=\"" + Ext + "\" k=\"v\"/>"
            + "<a:lumOff val=\"25000\" x:flag=\"y\" />"
            + "</a:srgbClr></a:solidFill></a:root>";
        Assert.AreEqual(expected, Write(spec));
    }

    [TestMethod]
    public void ChildrenOfOneIndexKeepTheirOrder_AndAnIndexOfTheTransformCountMeansAfterAll()
    {
        ColorSpec spec = ColorSpec.FromHex("000000")
            .WithTransforms([new ColorTransform(ColorTransformKind.Alpha, 1_000), new ColorTransform(ColorTransformKind.Alpha, 2_000)])
            .WithOpaqueChildren(
            [
                new OpaqueChild(0, "<q:a xmlns:q=\"urn:q\"/>"),
                new OpaqueChild(0, "<q:b xmlns:q=\"urn:q\"/>"),
                new OpaqueChild(2, "<q:c xmlns:q=\"urn:q\"/>"),
                new OpaqueChild(2, "<q:d xmlns:q=\"urn:q\"/>"),
            ]);

        string expected = Declaration
            + "<a:root xmlns:a=\"" + A + "\"><a:solidFill>"
            + "<a:srgbClr val=\"000000\">"
            + "<q:a xmlns:q=\"urn:q\"/><q:b xmlns:q=\"urn:q\"/><a:alpha val=\"1000\" /><a:alpha val=\"2000\" /><q:c xmlns:q=\"urn:q\"/><q:d xmlns:q=\"urn:q\"/>"
            + "</a:srgbClr></a:solidFill></a:root>";
        Assert.AreEqual(expected, Write(spec, declareExtension: false));
    }

    [TestMethod]
    public void ColorWithOnlyChildrenAndNoTransforms_IsNotEmpty()
    {
        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent1).WithOpaqueChildren([new OpaqueChild(0, "<q:a xmlns:q=\"urn:q\"/>")]);
        string expected = Declaration
            + "<a:root xmlns:a=\"" + A + "\"><a:solidFill><a:schemeClr val=\"accent1\"><q:a xmlns:q=\"urn:q\"/></a:schemeClr></a:solidFill></a:root>";
        Assert.AreEqual(expected, Write(spec, declareExtension: false));
    }

    [TestMethod]
    public void AttributeInANamespaceThatNothingDeclares_GetsAPrefixOnItsElement()
    {
        ColorSpec spec = ColorSpec.FromHex("000000")
            .WithTransforms([new ColorTransform(ColorTransformKind.Alpha, 1_000)])
            .WithOpaqueAttributes([new OpaqueAttribute(0, "urn:other", "mark", "m")]);

        string written = Write(spec, declareExtension: false);
        XElement alpha = XDocument.Parse(written).Root!.Elements().Single().Elements().Single().Elements().Single();
        Assert.AreEqual("m", (string?)alpha.Attribute(XName.Get("mark", "urn:other")));
        Assert.AreEqual("1000", (string?)alpha.Attribute("val"));
    }

    [TestMethod]
    public void AttributeWithoutNamespace_ThatTheWriterWritesItself_IsNotWrittenTwice()
    {
        // Such a spec is not read from a file (the reader keeps only what it does not read); an API caller can build it, and the element must stay well-formed.
        ColorSpec spec = ColorSpec.FromHex("112233")
            .WithTransforms([new ColorTransform(ColorTransformKind.Alpha, 1_000)])
            .WithOpaqueAttributes(
            [
                new OpaqueAttribute(OpaqueAttribute.OnColorElement, null, "val", "ignored"),
                new OpaqueAttribute(0, null, "val", "ignored"),
                new OpaqueAttribute(0, null, "keep", "k"),
            ]);

        string expected = Declaration
            + "<a:root xmlns:a=\"" + A + "\"><a:solidFill><a:srgbClr val=\"112233\"><a:alpha val=\"1000\" keep=\"k\" /></a:srgbClr></a:solidFill></a:root>";
        Assert.AreEqual(expected, Write(spec, declareExtension: false));
    }

    [TestMethod]
    public void OpaqueAttributesInAnyOrder_AreWrittenOnTheirElementsInTheOrderOfTheList()
    {
        // 2,000 transforms, each with two attributes, listed from the last transform to the first and the pair of each transform in order: the grouping is by element, not by position.
        const int Count = 2_000;
        ColorTransform[] transforms = [.. Enumerable.Range(0, Count).Select(i => new ColorTransform(ColorTransformKind.Alpha, i % 100_000))];
        var attributes = new List<OpaqueAttribute>();
        for (int i = Count - 1; i >= 0; i--)
        {
            attributes.Add(new OpaqueAttribute(i, null, "first", i.ToString(CultureInfo.InvariantCulture)));
            attributes.Add(new OpaqueAttribute(i, null, "second", "s"));
        }

        attributes.Add(new OpaqueAttribute(OpaqueAttribute.OnColorElement, null, "root", "r"));
        ColorSpec spec = ColorSpec.FromHex("000000").WithTransforms(transforms).WithOpaqueAttributes(attributes);

        XElement color = XDocument.Parse(Write(spec)).Root!.Elements().Single().Elements().Single();
        Assert.AreEqual("r", (string?)color.Attribute("root"));
        XElement[] elements = [.. color.Elements()];
        Assert.AreEqual(Count, elements.Length);
        for (int i = 0; i < Count; i++)
        {
            Assert.AreEqual(i.ToString(CultureInfo.InvariantCulture), (string?)elements[i].Attribute("first"));
            Assert.AreEqual("s", (string?)elements[i].Attribute("second"));
            Assert.AreEqual(3, elements[i].Attributes().Count());
            Assert.AreEqual("first", elements[i].Attributes().ElementAt(1).Name.LocalName);
        }
    }

    [TestMethod]
    public void ColorWithoutOpaqueContent_IsWrittenAsBefore()
    {
        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent1)
            .WithTransforms([new ColorTransform(ColorTransformKind.LuminanceModulation, 75_000), new ColorTransform(ColorTransformKind.Gray, 0)]);
        string expected = Declaration
            + "<a:root xmlns:a=\"" + A + "\"><a:solidFill><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\" /><a:gray /></a:schemeClr></a:solidFill></a:root>";
        Assert.AreEqual(expected, Write(spec, declareExtension: false));
    }
}
